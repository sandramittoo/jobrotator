using System.Collections.Concurrent;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Records what the API asked Clerk to do, and never calls Clerk.</summary>
public sealed class FakeClerkClient : IClerkClient
{
    private readonly ConcurrentQueue<(string ClerkId, Role Role)> _roles = new();

    public IReadOnlyList<(string ClerkId, Role Role)> Roles => _roles.ToArray();

    private readonly ConcurrentQueue<string> _cleared = new();

    /// <summary>Users whose role was taken off, in order.</summary>
    public IReadOnlyList<string> Cleared => _cleared.ToArray();

    /// <summary>Email (lower case) to Clerk user id, for <see cref="FindUserIdByEmailAsync"/>.</summary>
    public ConcurrentDictionary<string, string> Users { get; } = new();

    /// <summary>
    /// What Clerk has verified for each user. A user not listed has a verified "{clerkId}@example.test" and no phone,
    /// so joining works without setup; add an entry to change that.
    /// </summary>
    public ConcurrentDictionary<string, ClerkContact> Contacts { get; } = new();

    /// <summary>When set, <see cref="SetRoleAsync"/> and <see cref="GetContactAsync"/> throw, as if Clerk were down.</summary>
    public bool Down { get; set; }

    public void Clear()
    {
        _roles.Clear();
        _cleared.Clear();
        Users.Clear();
        Contacts.Clear();
        Down = false;
    }

    public Task<ClerkContact?> GetContactAsync(string clerkId, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Clerk is down.");
        return Task.FromResult<ClerkContact?>(Contacts.TryGetValue(clerkId, out var c) ? c : new ClerkContact($"{clerkId}@example.test", []));
    }

    public Task SetRoleAsync(string clerkId, Role role, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Clerk is down.");
        _roles.Enqueue((clerkId, role));
        return Task.CompletedTask;
    }

    public Task ClearRoleAsync(string clerkId, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("Clerk is down.");
        _cleared.Enqueue(clerkId);
        return Task.CompletedTask;
    }

    public Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct) =>
        Task.FromResult(Users.TryGetValue(email.ToLowerInvariant(), out var id) ? id : null);
}
