using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Clerk.BackendAPI;
using Clerk.BackendAPI.Models.Operations;
using JobRotator.Api.Config;
using JobRotator.Api.Domain;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

/// <summary>
/// What Clerk has confirmed about a person: their primary email when it is verified, and every verified phone number in E.164.
/// <paramref name="Person"/> is who they say they are, for the users table.
/// </summary>
public sealed record ClerkContact(string? VerifiedEmail, IReadOnlyList<string> VerifiedPhones, ClerkPerson? Person = null);

/// <summary>The few things the API asks Clerk to do for it.</summary>
public interface IClerkClient
{
    /// <summary>Records the person's role in their Clerk public metadata.</summary>
    Task SetRoleAsync(string clerkId, Role role, CancellationToken ct);

    /// <summary>Removes the role from the user's public metadata, so the site stops sending them to a role's pages.</summary>
    Task ClearRoleAsync(string clerkId, CancellationToken ct);

    /// <summary>The Clerk user id whose verified email address this is, or null when nobody has verified it.</summary>
    Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct);

    /// <summary>What Clerk has verified for this user, or null when Clerk has no such user. Emails and phones sent by the browser are never trusted instead.</summary>
    Task<ClerkContact?> GetContactAsync(string clerkId, CancellationToken ct);
}

/// <summary>
/// Talks to Clerk's backend API with CLERK_SECRET_KEY. The key is only read when a call is made. Reads go to the REST API
/// directly: the SDK's verification types are unions that are awkward to read, and only a few fields are needed.
/// </summary>
public sealed class ClerkHttpClient(IOptions<AppOptions> options, IHttpClientFactory http) : IClerkClient
{
    public const string HttpClientName = "clerk";

    private readonly Lazy<ClerkBackendApi> _api = new(() => new ClerkBackendApi(bearerAuth: SecretKey(options)));

    private static string SecretKey(IOptions<AppOptions> options) =>
        options.Value.ClerkSecretKey ?? throw new InvalidOperationException("CLERK_SECRET_KEY is not set.");

    public async Task SetRoleAsync(string clerkId, Role role, CancellationToken ct) =>
        await _api.Value.Users.UpdateMetadataAsync(clerkId, new UpdateUserMetadataRequestBody
        {
            PublicMetadata = new Dictionary<string, object> { ["role"] = role.ToString().ToLowerInvariant() },
        });

    public async Task ClearRoleAsync(string clerkId, CancellationToken ct)
    {
        // Clerk merges metadata on PATCH; a null value removes the key.
        using var req = new HttpRequestMessage(HttpMethod.Patch, $"users/{Uri.EscapeDataString(clerkId)}/metadata")
        {
            Content = JsonContent.Create(new { public_metadata = new Dictionary<string, object?> { ["role"] = null } }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SecretKey(options));
        using var res = await http.CreateClient(HttpClientName).SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
    }

    public async Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct)
    {
        using var doc = await GetAsync($"users?email_address={Uri.EscapeDataString(email)}&limit=10", ct);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        // Only an address the person has proved they own counts: an unverified copy on someone else's account must not.
        foreach (var user in doc.RootElement.EnumerateArray())
        {
            var owns = Items(user, "email_addresses").Any(e =>
                string.Equals(Str(e, "email_address"), email, StringComparison.OrdinalIgnoreCase) && Verified(e));
            if (owns) return Str(user, "id");
        }
        return null;
    }

    public async Task<ClerkContact?> GetContactAsync(string clerkId, CancellationToken ct)
    {
        using var doc = await GetAsync($"users/{Uri.EscapeDataString(clerkId)}", ct);
        return doc is null ? null : ReadContact(doc.RootElement);
    }

    /// <summary>Reads Clerk's user JSON: the primary email only when verified, and the verified phone numbers.</summary>
    public static ClerkContact ReadContact(JsonElement user)
    {
        var primaryId = Str(user, "primary_email_address_id");
        var email = Items(user, "email_addresses")
            .Where(e => primaryId is not null && Str(e, "id") == primaryId && Verified(e))
            .Select(e => Str(e, "email_address"))
            .FirstOrDefault();
        var phones = Items(user, "phone_numbers").Where(Verified)
            .Select(e => Domain.PhoneNumbers.ToE164(Str(e, "phone_number")))
            .OfType<string>().Distinct().ToList();
        return new ClerkContact(email, phones, ClerkPerson.Read(user, DateTimeOffset.UtcNow));
    }

    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SecretKey(options));
        using var res = await http.CreateClient(HttpClientName).SendAsync(req, ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        await using var body = await res.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(body, cancellationToken: ct);
    }

    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Verified(JsonElement e) =>
        e.TryGetProperty("verification", out var v) && v.ValueKind == JsonValueKind.Object && Str(v, "status") == "verified";
}
