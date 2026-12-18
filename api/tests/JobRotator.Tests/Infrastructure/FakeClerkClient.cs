using System.Collections.Concurrent;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Records what the API asked Clerk to do, and never calls Clerk.</summary>
public sealed class FakeClerkClient : IClerkClient
{
    private readonly ConcurrentQueue<(string ClerkId, Role Role)> _roles = new();

    public IReadOnlyList<(string ClerkId, Role Role)> Roles => _roles.ToArray();

    /// <summary>Email (lower case) to Clerk user id, for <see cref="FindUserIdByEmailAsync"/>.</summary>
    public ConcurrentDictionary<string, string> Users { get; } = new();

    /// <summary>When set, <see cref="SetRoleAsync"/> throws, as if Clerk were down.</summary>
    public bool Down { get; set; }

    public void Clear()
    {
        _roles.Clear();
        Users.Clear();
        Down = false;
    }

    public Task SetRoleAsync(string clerkId, Role role, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Clerk is down.");
        _roles.Enqueue((clerkId, role));
        return Task.CompletedTask;
    }

    public Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct) =>
        Task.FromResult(Users.TryGetValue(email.ToLowerInvariant(), out var id) ? id : null);
}
