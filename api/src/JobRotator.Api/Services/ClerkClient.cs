using Clerk.BackendAPI;
using Clerk.BackendAPI.Models.Operations;
using JobRotator.Api.Config;
using JobRotator.Api.Domain;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

/// <summary>The few things the API asks Clerk to do for it.</summary>
public interface IClerkClient
{
    /// <summary>Records the person's role in their Clerk public metadata.</summary>
    Task SetRoleAsync(string clerkId, Role role, CancellationToken ct);

    /// <summary>The Clerk user id for an email address, or null when nobody has signed up with it.</summary>
    Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct);
}

/// <summary>Talks to Clerk's backend API with CLERK_SECRET_KEY. The client is built on first use, so the key is only needed when a call is made.</summary>
public sealed class ClerkHttpClient(IOptions<AppOptions> options) : IClerkClient
{
    private readonly Lazy<ClerkBackendApi> _api = new(() => new ClerkBackendApi(
        bearerAuth: options.Value.ClerkSecretKey ?? throw new InvalidOperationException("CLERK_SECRET_KEY is not set.")));

    public async Task SetRoleAsync(string clerkId, Role role, CancellationToken ct) =>
        await _api.Value.Users.UpdateMetadataAsync(clerkId, new UpdateUserMetadataRequestBody
        {
            PublicMetadata = new Dictionary<string, object> { ["role"] = role.ToString().ToLowerInvariant() },
        });

    public async Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct)
    {
        var res = await _api.Value.Users.ListAsync(new GetUserListRequest { EmailAddress = [email], Limit = 1 });
        return res.UserList?.FirstOrDefault()?.Id;
    }
}
