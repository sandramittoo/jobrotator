using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Commands;

/// <summary><c>grant-admin &lt;email&gt;</c>: makes the Clerk user with that email an admin. The only way anyone becomes one.</summary>
public static class GrantAdmin
{
    public const string Actor = "cli:grant-admin";

    /// <summary>Returns the process exit code: 0 when the person is an admin afterwards, 1 with a message otherwise.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output, CancellationToken ct)
    {
        if (args is not [_, { Length: > 0 } email] || !System.Net.Mail.MailAddress.TryCreate(email.Trim(), out _))
        {
            await output.WriteLineAsync("Usage: grant-admin <email>");
            return 1;
        }
        email = email.Trim();

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clerk = scope.ServiceProvider.GetRequiredService<IClerkClient>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var clerkId = await clerk.FindUserIdByEmailAsync(email, ct);
        if (clerkId is null)
        {
            await output.WriteLineAsync($"No Clerk user has the email {email}. Ask them to sign up first, then run this again.");
            return 1;
        }

        var existing = await db.Accounts.AsNoTracking().Where(a => a.ClerkUserId == clerkId).Select(a => (Role?)a.Role).FirstOrDefaultAsync(ct);
        if (existing is Role.Member or Role.Employer)
        {
            await output.WriteLineAsync($"{email} already has a {existing.ToString()!.ToLowerInvariant()} account, and one sign-in cannot hold two roles.");
            return 1;
        }

        // The row and Clerk's role go in together, as for members and employers. Running it again for an admin just repeats the Clerk call.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (existing is null)
        {
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerkId, Role = Role.Admin });
            db.Record(time, Actor, "admin.grant", clerkId);
            await db.SaveChangesAsync(ct);
        }
        await clerk.SetRoleAsync(clerkId, Role.Admin, ct);
        await tx.CommitAsync(ct);

        await output.WriteLineAsync($"{email} is an admin.");
        return 0;
    }
}
