using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class AdminTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Admin = "admin_1";

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
        factory.Storage.Clear();
        await factory.SeedAccountAsync(Admin, Role.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private async Task<T> InDb<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task InDb(Func<AppDbContext, Task> write)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await write(db);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Joins through the API and finishes joining: Clerk vouches for the email and phone, and the agreement is signed.</summary>
    private async Task JoinAs(string clerkId, string name, string email, string skill = "Line cook", string? phone = null)
    {
        phone ??= TestJoining.NextPhone();
        factory.Clerk.Vouch(clerkId, email, phone);
        var res = await As(clerkId).PostAsJsonAsync("/v1/members", new
        {
            name,
            email,
            phone,
            location = "Toronto",
            anyLocation = false,
            headline = skill,
            about = "Ready for cover shifts.",
            skills = new[] { new { field = "Culinary", title = skill, years = 5 } },
            kinds = new[] { "cover" },
            hours = "either",
            availableFrom = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            groups = Array.Empty<string>(),
            referredBy = "",
            plan = "standard",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        await As(clerkId).SignAgreementAsync(name, Ct);
    }

    private async Task<Guid> MemberIdAsync(string email) =>
        await InDb(db => db.Members.AsNoTracking().Where(m => m.Email == email).Select(m => m.Id).SingleAsync(Ct));

    private async Task<Guid> SeedEmployerAsync(string name = "Lumen Kitchens")
    {
        var id = Guid.NewGuid();
        await InDb(db =>
        {
            db.Employers.Add(new EmployerEntity { Id = id, Name = name, Contact = "Sam", Email = $"{id:N}@example.test", Location = Location.Toronto, Joined = DateTimeOffset.UtcNow });
            return Task.CompletedTask;
        });
        return id;
    }

    private async Task<Guid> SeedOpeningAsync(Guid employerId)
    {
        var id = Guid.NewGuid();
        await InDb(db =>
        {
            db.Openings.Add(new OpeningEntity
            {
                Id = id,
                EmployerId = employerId,
                Title = "Line cook cover",
                Field = Category.Culinary,
                Kind = WorkKind.Cover,
                Location = Location.Toronto,
                Workplace = Workplace.OnSite,
                Hours = OpeningHours.Full,
                Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
                PayAmount = 2000,
                PayPeriod = PayPeriod.Hour,
                Spots = 1,
                Status = OpeningStatus.Open,
                Posted = DateTimeOffset.UtcNow,
                Origin = Origin.Posted,
            });
            return Task.CompletedTask;
        });
        return id;
    }

    private async Task<Guid> SeedCredentialWithProofAsync(Guid memberId)
    {
        var id = Guid.NewGuid();
        var key = $"proof/{memberId}/{id}/abc";
        await factory.Storage.PutAsync(key, new MemoryStream([1, 2, 3]), "application/pdf", Ct);
        await InDb(db =>
        {
            db.Credentials.Add(new CredentialEntity
            {
                Id = id,
                MemberId = memberId,
                Kind = CredentialKind.Certificate,
                Name = "Food Handler Certificate",
                Issuer = "Toronto Public Health",
                Year = "2024",
                ProofKey = key,
                ProofName = "proof.pdf",
                ProofType = "application/pdf",
                ProofSize = 3,
                UploadedAt = DateTimeOffset.UtcNow,
            });
            return Task.CompletedTask;
        });
        return id;
    }

    /// <summary>What was logged, less the signatures <see cref="JoinAs"/> leaves while setting members up (TrustTests covers those).</summary>
    private Task<List<AuditLogEntity>> AuditRows() => InDb(db => db.AuditLog.AsNoTracking()
        .Where(a => a.Action != "member.agreement.signed").OrderBy(a => a.At).ToListAsync(Ct));

    private async Task<QueueState> StateOf(Guid openingId, string email) =>
        await InDb(db => db.QueueEntries.AsNoTracking()
            .Where(q => q.OpeningId == openingId && db.Members.Any(m => m.Id == q.MemberId && m.Email == email))
            .Select(q => q.State).SingleAsync(Ct));

    public static TheoryData<string, string> AdminRoutes() => new()
    {
        { "GET", "/v1/admin/overview" },
        { "GET", "/v1/admin/members" },
        { "GET", "/v1/admin/members/00000000-0000-0000-0000-000000000001" },
        { "PATCH", "/v1/admin/members/00000000-0000-0000-0000-000000000001" },
        { "POST", "/v1/admin/credentials/00000000-0000-0000-0000-000000000001/verify" },
        { "GET", "/v1/admin/credentials/00000000-0000-0000-0000-000000000001/proof" },
        { "GET", "/v1/admin/employers" },
        { "GET", "/v1/admin/openings" },
        { "GET", "/v1/admin/openings/00000000-0000-0000-0000-000000000001/line" },
        { "POST", "/v1/admin/openings" },
        { "PATCH", "/v1/admin/openings/00000000-0000-0000-0000-000000000001/status" },
        { "GET", "/v1/admin/buyouts" },
    };

    [Theory, MemberData(nameof(AdminRoutes))]
    public async Task Members_and_employers_are_403_and_anonymous_is_401(string method, string route)
    {
        await factory.SeedAccountAsync("member_1", Role.Member);
        await factory.SeedAccountAsync("employer_1", Role.Employer);

        foreach (var who in new[] { "member_1", "employer_1" })
        {
            var res = await As(who).SendAsync(new HttpRequestMessage(new HttpMethod(method), route) { Content = JsonContent.Create(new { }) }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
            Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
        }

        var anon = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), route) { Content = JsonContent.Create(new { }) }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task Opening_line_lists_full_names_in_order_and_unknown_opening_is_404()
    {
        var employer = await SeedEmployerAsync();
        var opening = await SeedOpeningAsync(employer);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var respondBy = DateTimeOffset.UtcNow.AddHours(4);
        await InDb(db =>
        {
            foreach (var (id, name) in new[] { (first, "Ana Maria Lopez"), (second, "Ben Cole") })
                db.Members.Add(new MemberEntity
                {
                    // Finished joining: signed, with a confirmed number of their own.
                    AgreementVersion = SampleAgreement.Version,
                    AgreementName = "Test Member",
                    AgreementSignedAt = Fixtures.Now,
                    PhoneE164 = TestJoining.NextE164(),
                    PhoneVerifiedAt = Fixtures.Now,
                    Id = id,
                    Name = name,
                    Email = $"{id:N}@example.test",
                    Phone = "416 555 0100",
                    Location = Location.Toronto,
                    Headline = "Cook",
                    Kinds = [WorkKind.Cover],
                    Hours = Hours.Either,
                    AvailableFrom = DateOnly.FromDateTime(DateTime.UtcNow),
                    Groups = [],
                    ReferredBy = "",
                    Plan = MembershipId.Student,
                    Status = MemberStatus.Available,
                    Joined = DateTimeOffset.UtcNow,
                });
            db.QueueEntries.Add(new QueueEntryEntity { OpeningId = opening, MemberId = second, Position = 1, State = QueueState.Waiting });
            db.QueueEntries.Add(new QueueEntryEntity { OpeningId = opening, MemberId = first, Position = 0, State = QueueState.Offered, OfferedAt = DateTimeOffset.UtcNow, RespondBy = respondBy });
            return Task.CompletedTask;
        });

        var res = await As(Admin).GetAsync($"/v1/admin/openings/{opening}/line", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var line = (await Body(res)).GetProperty("line").EnumerateArray().ToList();
        Assert.Equal(["Ana Maria Lopez", "Ben Cole"], line.Select(l => l.GetProperty("name").GetString()));
        Assert.Equal([0, 1], line.Select(l => l.GetProperty("position").GetInt32()));
        Assert.Equal("offered", line[0].GetProperty("state").GetString());
        Assert.NotEqual(JsonValueKind.Null, line[0].GetProperty("respondBy").ValueKind);

        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).GetAsync($"/v1/admin/openings/{Guid.NewGuid()}/line", Ct)).StatusCode);
    }

    [Fact]
    public async Task Employer_token_is_403()
    {
        await factory.SeedAccountAsync("employer_1", Role.Employer);
        var res = await As("employer_1").GetAsync("/v1/admin/members", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Proof_url_is_logged()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var credential = await SeedCredentialWithProofAsync(await MemberIdAsync("ada@example.test"));

        var res = await As(Admin).GetAsync($"/v1/admin/credentials/{credential}/proof", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        var url = body.GetProperty("url").GetString()!;
        Assert.Contains("/abc", url);
        // Five minutes, not longer.
        var expires = long.Parse(url[(url.IndexOf("expires=", StringComparison.Ordinal) + 8)..]);
        var left = DateTimeOffset.FromUnixTimeSeconds(expires) - DateTimeOffset.UtcNow;
        Assert.InRange(left.TotalSeconds, 240, 301);

        var row = Assert.Single(await AuditRows());
        Assert.Equal(Admin, row.ActorClerkId);
        Assert.Equal("proof.read", row.Action);
        Assert.Equal(credential.ToString(), row.Target);
    }

    [Fact]
    public async Task Every_proof_view_adds_a_row()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var credential = await SeedCredentialWithProofAsync(await MemberIdAsync("ada@example.test"));

        await As(Admin).GetAsync($"/v1/admin/credentials/{credential}/proof", Ct);
        await As(Admin).GetAsync($"/v1/admin/credentials/{credential}/proof", Ct);

        Assert.Equal(2, (await AuditRows()).Count(r => r.Action == "proof.read"));
    }

    [Fact]
    public async Task Proof_for_a_credential_without_a_file_or_that_does_not_exist_is_404_and_not_logged()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var memberId = await MemberIdAsync("ada@example.test");
        var bare = Guid.NewGuid();
        await InDb(db =>
        {
            db.Credentials.Add(new CredentialEntity { Id = bare, MemberId = memberId, Kind = CredentialKind.Certificate, Name = "First Aid", Issuer = "Red Cross", Year = "2024" });
            return Task.CompletedTask;
        });

        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).GetAsync($"/v1/admin/credentials/{bare}/proof", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).GetAsync($"/v1/admin/credentials/{Guid.NewGuid()}/proof", Ct)).StatusCode);
        Assert.Empty(await AuditRows());
    }

    [Fact]
    public async Task Verifying_marks_the_credential_and_is_logged()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var credential = await SeedCredentialWithProofAsync(await MemberIdAsync("ada@example.test"));

        var res = await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{credential}/verify", new { verified = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("credential").GetProperty("verified").GetBoolean());
        Assert.True(await InDb(db => db.Credentials.AsNoTracking().Where(c => c.Id == credential).Select(c => c.Verified).SingleAsync(Ct)));
        var row = Assert.Single(await AuditRows());
        Assert.Equal((Admin, "credential.verify", $"{credential}:true"), (row.ActorClerkId, row.Action, row.Target));

        var undo = await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{credential}/verify", new { verified = false }, Ct);
        Assert.False((await Body(undo)).GetProperty("credential").GetProperty("verified").GetBoolean());
        Assert.Equal(2, (await AuditRows()).Count);
    }

    [Fact]
    public async Task Verifying_runs_the_lines_again_and_mails_new_offers()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var credential = await SeedCredentialWithProofAsync(await MemberIdAsync("ada@example.test"));
        // An opening that appeared after the member joined: nothing re-runs it until something changes.
        var opening = await SeedOpeningAsync(await SeedEmployerAsync());
        Assert.Equal(0, await InDb(db => db.QueueEntries.CountAsync(q => q.OpeningId == opening, Ct)));
        factory.Mailer.Clear();

        var res = await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{credential}/verify", new { verified = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));
        Assert.Contains(factory.Mailer.Sent, m => m.To.Contains("ada@example.test"));
    }

    [Fact]
    public async Task Verifying_something_with_no_proof_is_409_and_unknown_is_404()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var memberId = await MemberIdAsync("ada@example.test");
        var bare = Guid.NewGuid();
        await InDb(db =>
        {
            db.Credentials.Add(new CredentialEntity { Id = bare, MemberId = memberId, Kind = CredentialKind.Certificate, Name = "First Aid", Issuer = "Red Cross", Year = "2024" });
            return Task.CompletedTask;
        });

        Assert.Equal(HttpStatusCode.Conflict, (await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{bare}/verify", new { verified = true }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{Guid.NewGuid()}/verify", new { verified = true }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await As(Admin).PostAsJsonAsync($"/v1/admin/credentials/{bare}/verify", new { }, Ct)).StatusCode);
        Assert.Empty(await AuditRows());
    }

    /// <summary>The same app, but every save that adds an audit row fails.</summary>
    private WebApplicationFactory<Program> AppWithFailingAuditSaves() =>
        factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.ConfigureDbContext<AppDbContext>(o => o.AddInterceptors(new FailingAuditInterceptor()))));

    private sealed class FailingAuditInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<AuditLogEntity>().Any(e => e.State == EntityState.Added)
                ? throw new InvalidOperationException("audit table is down")
                : ValueTask.FromResult(result);
    }

    [Fact]
    public async Task A_failed_audit_save_after_a_committed_change_still_succeeds_and_mails()
    {
        var opening = await SeedOpeningAsync(await SeedEmployerAsync());
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        await JoinAs("user_bob", "Bob Member", "bob@example.test");
        factory.Mailer.Clear();

        using var app = AppWithFailingAuditSaves();
        var res = await app.CreateClient().SignedInAs(Admin).PatchAsJsonAsync(
            $"/v1/admin/members/{await MemberIdAsync("ada@example.test")}", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
        Assert.Contains(app.Services.GetRequiredService<MemoryMailer>().Sent, m => m.To.Contains("bob@example.test"));
        Assert.Empty(await AuditRows());
    }

    [Fact]
    public async Task An_engine_error_is_not_swallowed_by_the_audit_handling()
    {
        using var app = AppWithFailingAuditSaves();
        var res = await app.CreateClient().SignedInAs(Admin).PatchAsJsonAsync($"/v1/admin/members/{Guid.NewGuid()}", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Admin_pause_passes_offers_on()
    {
        var opening = await SeedOpeningAsync(await SeedEmployerAsync());
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        await JoinAs("user_bob", "Bob Member", "bob@example.test");
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));
        Assert.Equal(QueueState.Waiting, await StateOf(opening, "bob@example.test"));
        factory.Mailer.Clear();

        var res = await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{await MemberIdAsync("ada@example.test")}", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("paused", (await Body(res)).GetProperty("member").GetProperty("status").GetString());
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
        Assert.NotEqual(QueueState.Offered, await StateOf(opening, "ada@example.test"));
        Assert.Contains(factory.Mailer.Sent, m => m.To.Contains("bob@example.test"));
        var row = Assert.Single(await AuditRows());
        Assert.Equal((Admin, "member.status"), (row.ActorClerkId, row.Action));
        Assert.EndsWith(":paused", row.Target);
    }

    [Fact]
    public async Task Admin_can_bring_a_hired_member_back_to_available()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var id = await MemberIdAsync("ada@example.test");
        await InDb(async db => { (await db.Members.FindAsync([id], Ct))!.Status = MemberStatus.Hired; });

        var res = await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{id}", new { status = "available" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("available", (await Body(res)).GetProperty("member").GetProperty("status").GetString());
        Assert.Equal(MemberStatus.Available, await InDb(db => db.Members.AsNoTracking().Where(m => m.Id == id).Select(m => m.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Member_status_rejects_junk_and_unknown_members()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var id = await MemberIdAsync("ada@example.test");

        var junk = await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{id}", new { status = "retired" }, Ct);
        Assert.True(junk.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity);
        Assert.False((await Body(junk)).GetProperty("ok").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{Guid.NewGuid()}", new { status = "paused" }, Ct)).StatusCode);
        Assert.Empty(await AuditRows());
    }

    [Fact]
    public async Task Search_finds_by_skill_title()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test", skill: "Line cook");
        await JoinAs("user_bob", "Bob Member", "bob@example.test", skill: "Pastry chef", phone: "416-555-0100");

        var res = await As(Admin).GetAsync("/v1/admin/members?q=PASTRY", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var member = Assert.Single((await Body(res)).GetProperty("members").EnumerateArray());
        Assert.Equal("Bob Member", member.GetProperty("name").GetString());
        // Admins may see contact details.
        Assert.Equal("bob@example.test", member.GetProperty("email").GetString());
        Assert.Equal("416-555-0100", member.GetProperty("phone").GetString());
    }

    [Fact]
    public async Task Search_matches_name_and_email_and_filters_by_status_and_treats_percent_literally()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        await JoinAs("user_bob", "Bob Member", "bob@example.test");
        await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{await MemberIdAsync("bob@example.test")}", new { status = "paused" }, Ct);

        async Task<string[]> Names(string query)
        {
            var res = await As(Admin).GetAsync($"/v1/admin/members{query}", Ct);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            return [.. (await Body(res)).GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()!).Order()];
        }

        Assert.Equal(["Ada Member"], await Names("?q=ada"));
        Assert.Equal(["Bob Member"], await Names("?q=BOB@EXAMPLE"));
        Assert.Equal(["Bob Member"], await Names("?status=paused"));
        Assert.Equal(["Ada Member"], await Names("?status=available&q=member"));
        Assert.Equal(["Ada Member", "Bob Member"], await Names(""));
        Assert.Empty(await Names("?q=%25"));
        Assert.Empty(await Names("?q=zzz"));
        var bad = await As(Admin).GetAsync("/v1/admin/members?status=retired", Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.True((await Body(bad)).GetProperty("errors").TryGetProperty("status", out _));
    }

    [Fact]
    public async Task Member_detail_includes_credentials_and_404s_for_unknown()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        var id = await MemberIdAsync("ada@example.test");
        await SeedCredentialWithProofAsync(id);

        var res = await As(Admin).GetAsync($"/v1/admin/members/{id}", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var member = (await Body(res)).GetProperty("member");
        Assert.Equal("ada@example.test", member.GetProperty("email").GetString());
        Assert.Equal(1, member.GetProperty("credentials").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).GetAsync($"/v1/admin/members/{Guid.NewGuid()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Overview_counts_and_recent_activity()
    {
        var employer = await SeedEmployerAsync("Lumen Kitchens");
        var opening = await SeedOpeningAsync(employer);
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        await JoinAs("user_bob", "Bob Member", "bob@example.test");
        await As(Admin).PatchAsJsonAsync($"/v1/admin/members/{await MemberIdAsync("bob@example.test")}", new { status = "paused" }, Ct);
        await InDb(db =>
        {
            db.Buyouts.Add(new BuyoutEntity { Id = Guid.NewGuid(), MemberId = db.Members.Single(m => m.Email == "ada@example.test").Id, EmployerId = employer, Role = "Cook", AmountCents = 500000, Status = BuyoutStatus.Offered, CreatedAt = DateTimeOffset.UtcNow });
            return Task.CompletedTask;
        });

        var res = await As(Admin).GetAsync("/v1/admin/overview", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.Equal(1, body.GetProperty("members").GetProperty("available").GetInt32());
        Assert.Equal(1, body.GetProperty("members").GetProperty("paused").GetInt32());
        Assert.Equal(0, body.GetProperty("members").GetProperty("hired").GetInt32());
        Assert.Equal(1, body.GetProperty("openOpenings").GetInt32());
        Assert.Equal(1, body.GetProperty("offersOut").GetInt32());
        Assert.Equal(1, body.GetProperty("buyouts").GetProperty("offered").GetInt32());
        var activity = body.GetProperty("activity").EnumerateArray().ToList();
        Assert.InRange(activity.Count, 1, 30);
        Assert.All(activity, a => Assert.False(string.IsNullOrWhiteSpace(a.GetProperty("text").GetString())));
        Assert.Contains(activity, a => a.GetProperty("text").GetString()!.Contains("Ada Member"));
        Assert.Contains(activity, a => a.GetProperty("text").GetString()!.Contains("Line cook cover"));
        var times = activity.Select(a => a.GetProperty("at").GetDateTimeOffset()).ToList();
        Assert.Equal(times.OrderByDescending(t => t), times);
        Assert.DoesNotContain(activity, a => a.GetProperty("text").GetString()!.Contains('\u2014'));
        _ = opening;
    }

    private static object NewOpening(Guid? employerId) => new
    {
        employerId,
        title = "Pastry chef cover",
        field = "Culinary",
        kind = "cover",
        coverReason = "Sick day",
        location = "Toronto",
        workplace = "On-site",
        hours = "full",
        start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10).ToString("yyyy-MM-dd"),
        end = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(11).ToString("yyyy-MM-dd"),
        pay = new { amount = 2200, period = "hour" },
        summary = "Cover a sick day.",
        requirements = Array.Empty<string>(),
        requiredCredentials = Array.Empty<string>(),
        spots = 1,
    };

    [Fact]
    public async Task Admin_posts_an_opening_for_an_employer_and_offers_go_out()
    {
        await JoinAs("user_ada", "Ada Member", "ada@example.test", skill: "Pastry chef");
        var employer = await SeedEmployerAsync();
        factory.Mailer.Clear();

        var res = await As(Admin).PostAsJsonAsync("/v1/admin/openings", NewOpening(employer), Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await Body(res);
        var id = body.GetProperty("opening").GetProperty("id").GetGuid();
        Assert.Equal("Lumen Kitchens", body.GetProperty("employerName").GetString());
        Assert.Equal(1, body.GetProperty("counts").GetProperty("offered").GetInt32());
        Assert.Contains(factory.Mailer.Sent, m => m.To.Contains("ada@example.test"));
        var row = Assert.Single(await AuditRows());
        Assert.Equal((Admin, "opening.post", id.ToString()), (row.ActorClerkId, row.Action, row.Target));
    }

    [Fact]
    public async Task Admin_opening_needs_a_real_employer_and_valid_fields()
    {
        var missing = await As(Admin).PostAsJsonAsync("/v1/admin/openings", NewOpening(null), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        Assert.True((await Body(missing)).GetProperty("errors").TryGetProperty("employerId", out _));

        var unknown = await As(Admin).PostAsJsonAsync("/v1/admin/openings", NewOpening(Guid.NewGuid()), Ct);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        var bad = await As(Admin).PostAsJsonAsync("/v1/admin/openings", new { employerId = await SeedEmployerAsync(), title = "x", field = "Culinary", kind = "cover", location = "Toronto", workplace = "On-site", hours = "full", start = "2030-01-01", summary = "", requirements = Array.Empty<string>(), requiredCredentials = Array.Empty<string>(), spots = 1 }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        var errors = (await Body(bad)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("title", out _) && errors.TryGetProperty("summary", out _));
        Assert.Empty(await AuditRows());
    }

    [Fact]
    public async Task Admin_pausing_an_opening_takes_offers_back_and_filled_cannot_change()
    {
        var opening = await SeedOpeningAsync(await SeedEmployerAsync());
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));

        var res = await As(Admin).PatchAsJsonAsync($"/v1/admin/openings/{opening}/status", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("paused", (await Body(res)).GetProperty("opening").GetProperty("status").GetString());
        Assert.Equal(QueueState.Waiting, await StateOf(opening, "ada@example.test"));
        var row = Assert.Single(await AuditRows());
        Assert.Equal(("opening.status", $"{opening}:paused"), (row.Action, row.Target));

        await InDb(async db => { (await db.Openings.FindAsync([opening], Ct))!.Status = OpeningStatus.Filled; });
        Assert.Equal(HttpStatusCode.Conflict, (await As(Admin).PatchAsJsonAsync($"/v1/admin/openings/{opening}/status", new { status = "open" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).PatchAsJsonAsync($"/v1/admin/openings/{Guid.NewGuid()}/status", new { status = "open" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await As(Admin).PatchAsJsonAsync($"/v1/admin/openings/{opening}/status", new { status = "filled" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Lists_show_employers_openings_and_buyouts()
    {
        var employer = await SeedEmployerAsync("Lumen Kitchens");
        await SeedOpeningAsync(employer);
        await JoinAs("user_ada", "Ada Member", "ada@example.test");
        await InDb(db =>
        {
            db.Buyouts.Add(new BuyoutEntity { Id = Guid.NewGuid(), MemberId = db.Members.Single().Id, EmployerId = employer, Role = "Cook", AmountCents = 500000, Status = BuyoutStatus.Offered, CreatedAt = DateTimeOffset.UtcNow });
            return Task.CompletedTask;
        });

        var employers = (await Body(await As(Admin).GetAsync("/v1/admin/employers", Ct))).GetProperty("employers");
        Assert.Equal("Lumen Kitchens", Assert.Single(employers.EnumerateArray()).GetProperty("name").GetString());

        var openings = (await Body(await As(Admin).GetAsync("/v1/admin/openings", Ct))).GetProperty("openings");
        var opening = Assert.Single(openings.EnumerateArray());
        Assert.Equal("Line cook cover", opening.GetProperty("opening").GetProperty("title").GetString());
        Assert.Equal("Lumen Kitchens", opening.GetProperty("employerName").GetString());
        Assert.Equal(1, opening.GetProperty("counts").GetProperty("offered").GetInt32());

        var buyouts = (await Body(await As(Admin).GetAsync("/v1/admin/buyouts", Ct))).GetProperty("buyouts");
        Assert.Equal(500000, Assert.Single(buyouts.EnumerateArray()).GetProperty("amount").GetInt64());
    }

    [Fact]
    public async Task An_admin_can_give_admin_access_by_email()
    {
        factory.Clerk.Users["sandra@example.test"] = "user_sandra";

        var res = await As(Admin).PostAsJsonAsync("/v1/admin/admins", new { email = " Sandra@Example.test " }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("sandra@example.test", (await Body(res)).GetProperty("email").GetString());
        Assert.Contains(("user_sandra", Role.Admin), factory.Clerk.Roles);
        Assert.Equal(HttpStatusCode.OK, (await As("user_sandra").GetAsync("/v1/admin/overview", Ct)).StatusCode);
        Assert.Contains(await AuditRows(), r => r is { ActorClerkId: Admin, Action: "admin.grant", Target: "user_sandra" });
    }

    [Fact]
    public async Task Admins_are_listed_and_one_can_be_removed_at_once()
    {
        await factory.SeedAccountAsync("user_old_admin", Role.Admin);
        factory.Clerk.Contacts["user_old_admin"] = new ClerkContact("old@example.test", []);

        var list = await Body(await As(Admin).GetAsync("/v1/admin/admins", Ct));
        var admins = list.GetProperty("admins").EnumerateArray().ToList();
        Assert.Equal(2, admins.Count);
        Assert.Contains(admins, a => a.GetProperty("email").GetString() == "old@example.test" && !a.GetProperty("you").GetBoolean());
        Assert.Contains(admins, a => a.GetProperty("clerkId").GetString() == Admin && a.GetProperty("you").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await As("user_old_admin").GetAsync("/v1/admin/overview", Ct)).StatusCode);

        var res = await As(Admin).DeleteAsync("/v1/admin/admins/user_old_admin", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        // Gone on the very next request, whatever their token or Clerk's label says.
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_old_admin").GetAsync("/v1/admin/overview", Ct)).StatusCode);
        Assert.Equal(["user_old_admin"], factory.Clerk.Cleared);
        Assert.Contains(await AuditRows(), r => r is { ActorClerkId: Admin, Action: "admin.revoke", Target: "user_old_admin" });
    }

    [Fact]
    public async Task Nobody_removes_their_own_admin_access_and_only_admins_can_be_removed()
    {
        await factory.SeedAccountAsync("user_ada", Role.Member);

        Assert.Equal(HttpStatusCode.Conflict, (await As(Admin).DeleteAsync($"/v1/admin/admins/{Admin}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).DeleteAsync("/v1/admin/admins/user_ada", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(Admin).DeleteAsync("/v1/admin/admins/user_nobody", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_ada").DeleteAsync($"/v1/admin/admins/{Admin}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As(Admin).GetAsync("/v1/admin/overview", Ct)).StatusCode);
    }

    [Fact]
    public async Task Removing_an_admin_while_clerk_is_down_still_takes_access_away()
    {
        await factory.SeedAccountAsync("user_old_admin", Role.Admin);
        factory.Clerk.Down = true;

        Assert.Equal(HttpStatusCode.OK, (await As(Admin).DeleteAsync("/v1/admin/admins/user_old_admin", Ct)).StatusCode);

        factory.Clerk.Down = false;
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_old_admin").GetAsync("/v1/admin/overview", Ct)).StatusCode);
    }

    [Fact]
    public async Task Giving_admin_access_to_an_unknown_email_is_404_with_a_message()
    {
        var res = await As(Admin).PostAsJsonAsync("/v1/admin/admins", new { email = "nobody@example.test" }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains("sign up first", (await Body(res)).GetProperty("message").GetString());
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task Giving_admin_access_to_a_member_is_409_and_changes_nothing()
    {
        await JoinAs("user_member", "Pat Member", "pat@example.test");
        factory.Clerk.Users["pat@example.test"] = "user_member";
        var rolesBefore = factory.Clerk.Roles.Count;

        var res = await As(Admin).PostAsJsonAsync("/v1/admin/admins", new { email = "pat@example.test" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("member account", (await Body(res)).GetProperty("message").GetString());
        Assert.Equal(rolesBefore, factory.Clerk.Roles.Count);
    }

    [Fact]
    public async Task Giving_admin_access_needs_a_real_email_and_an_admin()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await As(Admin).PostAsJsonAsync("/v1/admin/admins", new { email = "not an email" }, Ct)).StatusCode);
        await JoinAs("user_member", "Pat Member", "pat@example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_member").PostAsJsonAsync("/v1/admin/admins", new { email = "x@example.test" }, Ct)).StatusCode);
    }

    private async Task<(int Code, string Output)> GrantAsync(params string[] args)
    {
        var output = new StringWriter();
        var code = await GrantAdmin.RunAsync(factory.Services, ["grant-admin", .. args], output, Ct);
        return (code, output.ToString());
    }

    [Fact]
    public async Task Grant_admin_creates_the_account_and_tells_clerk()
    {
        factory.Clerk.Users["new.admin@example.test"] = "user_new_admin";

        var (code, output) = await GrantAsync("New.Admin@example.test");

        Assert.Equal(0, code);
        Assert.Contains("is an admin", output);
        var account = await InDb(db => db.Accounts.AsNoTracking().SingleAsync(a => a.ClerkUserId == "user_new_admin", Ct));
        Assert.Equal((Role.Admin, null, null), (account.Role, account.MemberId, account.EmployerId));
        Assert.Contains(("user_new_admin", Role.Admin), factory.Clerk.Roles);
        Assert.Equal(HttpStatusCode.OK, (await As("user_new_admin").GetAsync("/v1/admin/overview", Ct)).StatusCode);
        Assert.Contains(await AuditRows(), r => r is { Action: "admin.grant", Target: "user_new_admin" });
    }

    [Fact]
    public async Task Grant_admin_for_an_unknown_email_exits_1_with_a_message_and_changes_nothing()
    {
        var (code, output) = await GrantAsync("nobody@example.test");

        Assert.Equal(1, code);
        Assert.Contains("No one has signed up with nobody@example.test", output);
        Assert.Equal(1, await InDb(db => db.Accounts.CountAsync(Ct)));
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task Grant_admin_is_repeatable_and_refuses_members_and_bad_usage()
    {
        factory.Clerk.Users["again@example.test"] = "user_again";
        Assert.Equal(0, (await GrantAsync("again@example.test")).Code);
        Assert.Equal(0, (await GrantAsync("again@example.test")).Code);
        Assert.Equal(1, await InDb(db => db.Accounts.CountAsync(a => a.ClerkUserId == "user_again", Ct)));

        await factory.SeedAccountAsync("user_ada", Role.Member);
        factory.Clerk.Users["ada@example.test"] = "user_ada";
        Assert.Equal(1, (await GrantAsync("ada@example.test")).Code);
        Assert.Equal(Role.Member, await InDb(db => db.Accounts.AsNoTracking().Where(a => a.ClerkUserId == "user_ada").Select(a => a.Role).SingleAsync(Ct)));

        Assert.Equal(1, (await GrantAsync()).Code);
        Assert.Equal(1, (await GrantAsync("not-an-email")).Code);
    }

    [Fact]
    public async Task Grant_admin_leaves_no_account_when_clerk_is_down()
    {
        factory.Clerk.Users["down@example.test"] = "user_down";
        factory.Clerk.Down = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => GrantAsync("down@example.test"));

        Assert.Equal(0, await InDb(db => db.Accounts.CountAsync(a => a.ClerkUserId == "user_down", Ct)));
    }
}
