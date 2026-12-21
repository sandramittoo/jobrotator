using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace JobRotator.Tests.Infrastructure;

/// <summary>Seeds an <c>accounts</c> row (and the profile row its role needs) for a Clerk user.</summary>
public static class TestAccounts
{
    /// <summary>Each seeded member gets its own confirmed number, as the unique index requires.</summary>
    private static int _phones;

    public static async Task SeedAccountAsync(this ApiFactory factory, string clerkId, Role role, Guid? profileId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = profileId ?? Guid.NewGuid();
        var email = $"{clerkId}@example.test";

        switch (role)
        {
            case Role.Member:
                db.Members.Add(new MemberEntity
                {
                    Id = id,
                    Name = clerkId,
                    Email = email,
                    Location = Location.Toronto,
                    Kinds = [WorkKind.Cover],
                    Hours = Hours.Either,
                    AvailableFrom = Fixtures.Today,
                    Plan = MembershipId.Standard,
                    Status = MemberStatus.Available,
                    Joined = Fixtures.Now,
                    // Signed and confirmed, so seeded members can be offered work like anyone who finished joining.
                    AgreementVersion = SampleAgreement.Version,
                    AgreementName = clerkId,
                    AgreementSignedAt = Fixtures.Now,
                    PhoneE164 = $"+1416{Interlocked.Increment(ref _phones):D7}",
                    PhoneVerifiedAt = Fixtures.Now,
                });
                break;
            case Role.Employer:
                db.Employers.Add(new EmployerEntity
                {
                    Id = id,
                    Name = clerkId,
                    Contact = clerkId,
                    Email = email,
                    Location = Location.Toronto,
                    Joined = Fixtures.Now,
                });
                break;
        }

        db.Accounts.Add(new AccountEntity
        {
            ClerkUserId = clerkId,
            Role = role,
            MemberId = role == Role.Member ? id : null,
            EmployerId = role == Role.Employer ? id : null,
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
