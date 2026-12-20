using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Commands;

/// <summary>What happened when someone was given admin access.</summary>
public enum GrantOutcome { Granted, NoSuchUser, HasOtherRole }

/// <summary>
/// Makes the Clerk user with an email an admin. Used by the <c>grant-admin &lt;email&gt;</c> command and by
/// admins themselves from the staff view; these are the only ways anyone becomes one.
/// </summary>
public static class GrantAdmin
{
    public const string Actor = "cli:grant-admin";

    /// <summary>The message to show for an outcome other than <see cref="GrantOutcome.Granted"/>.</summary>
    public static string Explain(GrantOutcome outcome, string email, Role? otherRole) => outcome switch
    {
        GrantOutcome.NoSuchUser => $"No one has signed up with {email}. Ask them to sign up first, then try again.",
        GrantOutcome.HasOtherRole => $"{email} already has a {otherRole.ToString()!.ToLowerInvariant()} account, and one sign-in cannot hold two roles.",
        _ => $"{email} is an admin.",
    };

    public static async Task<(GrantOutcome Outcome, Role? OtherRole)> GrantAsync(
        AppDbContext db, IClerkClient clerk, TimeProvider time, string email, string actor, CancellationToken ct)
    {
        var clerkId = await clerk.FindUserIdByEmailAsync(email, ct);
        if (clerkId is null) return (GrantOutcome.NoSuchUser, null);

        var existing = await db.Accounts.AsNoTracking().Where(a => a.ClerkUserId == clerkId).Select(a => (Role?)a.Role).FirstOrDefaultAsync(ct);
        if (existing is Role.Member or Role.Employer) return (GrantOutcome.HasOtherRole, existing);

        // The row and Clerk's role go in together, as for members and employers. Granting it again just repeats the Clerk call.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (existing is null)
        {
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerkId, Role = Role.Admin });
            db.Record(time, actor, "admin.grant", clerkId);
            await db.SaveChangesAsync(ct);
        }
        await clerk.SetRoleAsync(clerkId, Role.Admin, ct);
        await tx.CommitAsync(ct);
        return (GrantOutcome.Granted, null);
    }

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
        var (outcome, other) = await GrantAsync(
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<IClerkClient>(),
            scope.ServiceProvider.GetRequiredService<TimeProvider>(),
            email, Actor, ct);
        await output.WriteLineAsync(Explain(outcome, email, other));
        return outcome == GrantOutcome.Granted ? 0 : 1;
    }
}
