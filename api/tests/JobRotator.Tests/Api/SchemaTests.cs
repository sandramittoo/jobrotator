using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class SchemaTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(postgres.ResetAsync());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private AsyncServiceScope NewScope() => factory.Services.CreateAsyncScope();

    private static MemberEntity NewMember(int n, string email = "ada@example.test") => new()
    {
        Id = Fixtures.Id(n),
        Name = "Ada Member",
        Email = email,
        Location = Location.Toronto,
        Kinds = [WorkKind.Cover],
        Hours = Hours.Either,
        AvailableFrom = Fixtures.Today,
        Plan = MembershipId.Standard,
        Status = MemberStatus.Available,
        Joined = Fixtures.Now,
    };

    private static EmployerEntity NewEmployer(int n, string email = "boss@example.test") => new()
    {
        Id = Fixtures.Id(n),
        Name = "Northpoint",
        Contact = "Bo Boss",
        Email = email,
        Location = Location.Toronto,
        Joined = Fixtures.Now,
    };

    private static OpeningEntity NewOpening(int n, Guid employerId) => new()
    {
        Id = Fixtures.Id(n),
        EmployerId = employerId,
        Title = "Line cook cover",
        Field = Category.CustomerService,
        Kind = WorkKind.Cover,
        CoverReason = CoverReason.SickDay,
        Location = Location.Toronto,
        Workplace = Workplace.OnSite,
        Hours = OpeningHours.Full,
        Start = Fixtures.Today.AddDays(7),
        Summary = "Cover a sick day.",
        Spots = 1,
        Status = OpeningStatus.Open,
        Posted = Fixtures.Now,
        Origin = Origin.Posted,
    };

    private static async Task<PostgresException> RejectedBy(AppDbContext db)
    {
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        return Assert.IsType<PostgresException>(ex.InnerException);
    }

    [Fact]
    public async Task Emails_are_unique_ignoring_case()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Members.Add(NewMember(1, "Ana@x.com"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.Members.Add(NewMember(2, "ana@X.com"));
        var error = await RejectedBy(db);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ix_members_email_lower", error.ConstraintName);
    }

    [Fact]
    public async Task Employer_emails_are_unique_ignoring_case()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(NewEmployer(1, "Boss@x.com"));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.Employers.Add(NewEmployer(2, "boss@X.COM"));
        var error = await RejectedBy(db);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ix_employers_email_lower", error.ConstraintName);
    }

    [Fact]
    public async Task Deleting_a_member_removes_their_lines()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(NewEmployer(10));
        db.Openings.Add(NewOpening(100, Fixtures.Id(10)));
        db.Members.Add(NewMember(1));
        db.MemberSkills.Add(new MemberSkillEntity { MemberId = Fixtures.Id(1), Rank = 0, Field = Category.Culinary, Title = "Cook", Years = 3 });
        db.Credentials.Add(new CredentialEntity { Id = Fixtures.Id(300), MemberId = Fixtures.Id(1), Kind = CredentialKind.Certificate, Name = "Food handler" });
        db.Placements.Add(new PlacementEntity { Id = Fixtures.Id(400), MemberId = Fixtures.Id(1), OpeningId = Fixtures.Id(100), Title = "Cook", EmployerName = "Northpoint", Start = Fixtures.Today });
        db.QueueEntries.Add(new QueueEntryEntity { OpeningId = Fixtures.Id(100), MemberId = Fixtures.Id(1), State = QueueState.Waiting, Position = 0 });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        // ExecuteDelete skips EF's own cascade handling, so this proves the database does the cascading.
        await db.Members.ExecuteDeleteAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, await db.QueueEntries.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.MemberSkills.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Credentials.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Placements.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Openings.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Deleting_an_opening_removes_its_line_but_keeps_placement_history()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(NewEmployer(10));
        db.Openings.Add(NewOpening(100, Fixtures.Id(10)));
        db.Members.Add(NewMember(1));
        db.Placements.Add(new PlacementEntity { Id = Fixtures.Id(400), MemberId = Fixtures.Id(1), OpeningId = Fixtures.Id(100), Title = "Cook", EmployerName = "Northpoint", Start = Fixtures.Today });
        db.QueueEntries.Add(new QueueEntryEntity { OpeningId = Fixtures.Id(100), MemberId = Fixtures.Id(1), State = QueueState.Waiting });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await db.Openings.ExecuteDeleteAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, await db.QueueEntries.CountAsync(TestContext.Current.CancellationToken));
        var placement = await db.Placements.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Null(placement.OpeningId);
    }

    [Fact]
    public async Task Enum_columns_store_site_strings()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Members.Add(NewMember(1));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var status = await ScalarAsync<string>("SELECT status::text FROM members");

        Assert.Equal("available", status);
    }

    [Fact]
    public async Task Enum_labels_with_spaces_and_hyphens_match_the_wire_names()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var member = NewMember(1);
        member.Groups = [Group.FairChance, Group.Student];
        member.Kinds = [WorkKind.Cover, WorkKind.Permanent];
        db.Employers.Add(NewEmployer(10));
        db.Members.Add(member);
        db.Openings.Add(NewOpening(100, Fixtures.Id(10)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["fair-chance", "student"], await ScalarAsync<string[]>("SELECT groups::text[] FROM members"));
        Assert.Equal(["cover", "permanent"], await ScalarAsync<string[]>("SELECT kinds::text[] FROM members"));
        Assert.Equal("Customer Service", await ScalarAsync<string>("SELECT field::text FROM openings"));
        Assert.Equal("Sick day", await ScalarAsync<string>("SELECT cover_reason::text FROM openings"));
        Assert.Equal("On-site", await ScalarAsync<string>("SELECT workplace::text FROM openings"));

        // And back again through EF.
        var loaded = await db.Members.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal([Group.FairChance, Group.Student], loaded.Groups);
    }

    [Fact]
    public async Task Array_columns_are_postgres_arrays()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var opening = NewOpening(100, Fixtures.Id(10));
        opening.Requirements = ["Food handler card", "Two years on a line"];
        opening.RequiredCredentials = ["Food handler"];
        db.Employers.Add(NewEmployer(10));
        db.Openings.Add(opening);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, await ScalarAsync<int>("SELECT cardinality(requirements) FROM openings"));
        Assert.Equal(["Food handler"], await ScalarAsync<string[]>("SELECT required_credentials FROM openings"));
    }

    [Fact]
    public async Task Constraints_reject_bad_rows()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(NewEmployer(10));
        db.Members.Add(NewMember(1));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Spots must be at least 1.
        var opening = NewOpening(100, Fixtures.Id(10));
        opening.Spots = 0;
        db.Openings.Add(opening);
        Assert.Equal("ck_openings_spots", (await RejectedBy(db)).ConstraintName);
        db.ChangeTracker.Clear();

        // Skill ranks are 0 to 2.
        db.MemberSkills.Add(new MemberSkillEntity { MemberId = Fixtures.Id(1), Rank = 3, Field = Category.Tech, Title = "Dev" });
        Assert.Equal("ck_member_skills_rank", (await RejectedBy(db)).ConstraintName);
        db.ChangeTracker.Clear();

        // One skill per rank.
        db.MemberSkills.Add(new MemberSkillEntity { MemberId = Fixtures.Id(1), Rank = 0, Field = Category.Tech, Title = "Dev" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.ChangeTracker.Clear();
        db.MemberSkills.Add(new MemberSkillEntity { MemberId = Fixtures.Id(1), Rank = 0, Field = Category.Finance, Title = "Audit" });
        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await RejectedBy(db)).SqlState);
        db.ChangeTracker.Clear();

        // Buyouts are for a positive amount.
        db.Buyouts.Add(new BuyoutEntity { Id = Fixtures.Id(500), MemberId = Fixtures.Id(1), EmployerId = Fixtures.Id(10), Role = "Cook", AmountCents = 0, Status = BuyoutStatus.Offered, CreatedAt = Fixtures.Now });
        Assert.Equal("ck_buyouts_amount", (await RejectedBy(db)).ConstraintName);
    }

    [Fact]
    public async Task An_account_is_an_admin_or_belongs_to_exactly_one_profile()
    {
        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(NewEmployer(10));
        db.Members.Add(NewMember(1));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.Accounts.Add(new AccountEntity { ClerkUserId = "user_admin", Role = Role.Admin });
        db.Accounts.Add(new AccountEntity { ClerkUserId = "user_member", Role = Role.Member, MemberId = Fixtures.Id(1) });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.Accounts.Add(new AccountEntity { ClerkUserId = "user_none", Role = Role.Member });
        Assert.Equal("ck_accounts_one_profile", (await RejectedBy(db)).ConstraintName);
        db.ChangeTracker.Clear();

        db.Accounts.Add(new AccountEntity { ClerkUserId = "user_both", Role = Role.Member, MemberId = Fixtures.Id(1), EmployerId = Fixtures.Id(10) });
        Assert.Equal("ck_accounts_one_profile", (await RejectedBy(db)).ConstraintName);
    }

    [Fact]
    public async Task Startup_migrations_are_safe_to_run_on_a_migrated_database()
    {
        await StartupMigrations.ApplyAsync(factory.Services, TestContext.Current.CancellationToken);

        await using var scope = NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();
        await using var cmd = dataSource.CreateCommand(sql);
        return (T)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
