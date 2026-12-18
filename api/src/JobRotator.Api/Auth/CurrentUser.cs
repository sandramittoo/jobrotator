using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Http;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Auth;

/// <summary>The signed-in caller. Their account row is read at most once per request.</summary>
public sealed class CurrentUser(IHttpContextAccessor http, AppDbContext db)
{
    private Task<AccountEntity?>? _account;

    public string ClerkId =>
        http.HttpContext?.User.FindFirst("sub")?.Value is { Length: > 0 } sub ? sub : throw ApiException.Unauthorized();

    public string? Email => http.HttpContext?.User.FindFirst("email")?.Value;

    public async Task<Role?> RoleAsync() => (await AccountAsync())?.Role;

    public async Task<Guid> MemberIdAsync() =>
        (await AccountAsync())?.MemberId ?? throw ApiException.Forbidden();

    public async Task<Guid> EmployerIdAsync() =>
        (await AccountAsync())?.EmployerId ?? throw ApiException.Forbidden();

    private Task<AccountEntity?> AccountAsync() => _account ??= LoadAsync(ClerkId);

    private Task<AccountEntity?> LoadAsync(string clerkId) =>
        db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.ClerkUserId == clerkId,
            http.HttpContext?.RequestAborted ?? CancellationToken.None);
}
