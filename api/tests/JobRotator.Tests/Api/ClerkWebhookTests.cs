using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace JobRotator.Tests.Api;

/// <summary>Clerk's user.updated and user.deleted webhooks, and the staging seed command that shares this file's fixtures.</summary>
[Collection(PostgresFixture.Collection)]
public sealed class ClerkWebhookTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid EmployerId = Fixtures.Id(200);
    private static readonly Guid Ada = Fixtures.Id(1);
    private static readonly Guid Bo = Fixtures.Id(2);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(Fixtures.Now);
    private readonly WebApplicationFactory<Program> _app;

    public ClerkWebhookTests(ApiFactory factory, PostgresFixture postgres)
    {
        _postgres = postgres;
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask InitializeAsync()
    {
        await _postgres.ResetAsync();
        _clock.SetUtcNow(Fixtures.Now);
        Mailer.Clear();
        Storage.Clear();
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(new EmployerEntity
        {
            Id = EmployerId,
            Name = "Northpoint Kitchen",
            Contact = "Bo Boss",
            Email = "boss@example.test",
            Location = Location.Toronto,
            Joined = Fixtures.Now.AddDays(-60),
        });
        db.Accounts.Add(new AccountEntity { ClerkUserId = "user_boss", Role = Role.Employer, EmployerId = EmployerId, CreatedAt = Fixtures.Now });
        foreach (var (n, id) in new[] { (1, Ada), (2, Bo) })
        {
            db.Members.Add(new MemberEntity
            {
                Id = id,
                Name = $"Member{n} Test",
                Email = $"m{n}@example.test",
                Phone = "416-555-0100",
                Location = Location.Toronto,
                Headline = "Line cook",
                About = "Ready for cover shifts.",
                ReferredBy = "A friend",
                Groups = [Group.Student],
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = MembershipId.Standard,
                Status = MemberStatus.Available,
                Joined = Fixtures.Now.AddDays(-50 + n),
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
            db.Accounts.Add(new AccountEntity { ClerkUserId = $"user_m{n}", Role = Role.Member, MemberId = id, CreatedAt = Fixtures.Now });
        }
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();
    private MemoryStorage Storage => _app.Services.GetRequiredService<MemoryStorage>();

    // ---------- signing ----------

    private static readonly string Secret = ApiFactory.ClerkWebhookSecret;

    private static string Sign(string secret, string id, long timestamp, string body)
    {
        var key = Convert.FromBase64String(secret["whsec_".Length..]);
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{body}")));
    }

    private Task<HttpResponseMessage> PostAsync(string body, string? secret = null, long? timestamp = null, bool withHeaders = true)
    {
        var ts = timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var id = "msg_" + Guid.NewGuid().ToString("N");
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/clerk") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (withHeaders)
        {
            request.Headers.Add("svix-id", id);
            request.Headers.Add("svix-timestamp", ts.ToString());
            request.Headers.Add("svix-signature", Sign(secret ?? Secret, id, ts, body));
        }
        return _app.CreateClient().SendAsync(request, Ct);
    }

    private static string Deleted(string clerkId) => JsonSerializer.Serialize(new { type = "user.deleted", data = new { id = clerkId, deleted = true, @object = "user" } });

    private static string Updated(string clerkId, string primaryId, params (string Id, string Email)[] emails) => JsonSerializer.Serialize(new
    {
        type = "user.updated",
        data = new { id = clerkId, primary_email_address_id = primaryId, email_addresses = emails.Select(e => new { id = e.Id, email_address = e.Email }) },
    });

    // ---------- data helpers ----------

    private AppDbContext Db() => _app.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    private async Task<(Guid Id, IReadOnlyList<OfferEvent> Offers)> PostOpeningAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var (opening, offers) = await scope.ServiceProvider.GetRequiredService<RotationEngine>().PostOpeningAsync(new NewOpening(
            EmployerId, "Line cook cover", Category.Culinary, WorkKind.Cover, CoverReason.SickDay, Location.Toronto,
            Workplace.OnSite, OpeningHours.Full, Fixtures.Today.AddDays(7), Fixtures.Today.AddDays(8), new Pay(2050, PayPeriod.Hour),
            "Cover a sick day.", [], [], 1), Origin.Posted, Ct);
        return (opening.Id, offers);
    }

    private async Task AddBuyoutAsync(Guid memberId)
    {
        await using var db = Db();
        db.Buyouts.Add(new BuyoutEntity
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            EmployerId = EmployerId,
            Role = "Cook",
            AmountCents = 150000,
            Message = "Join us",
            Status = BuyoutStatus.Offered,
            CreatedAt = Fixtures.Now,
        });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<string> AddProofAsync(Guid memberId)
    {
        var key = $"proofs/{Guid.NewGuid()}.pdf";
        await Storage.PutAsync(key, new MemoryStream("%PDF-1.4 proof"u8.ToArray()), "application/pdf", Ct);
        await using var db = Db();
        db.Credentials.Add(new CredentialEntity
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            Kind = CredentialKind.Certificate,
            Name = "Smart Serve",
            Issuer = "SSO",
            Year = "2025",
            ProofKey = key,
            ProofName = "smart-serve.pdf",
            ProofType = "application/pdf",
            ProofSize = 14,
            UploadedAt = Fixtures.Now,
        });
        await db.SaveChangesAsync(Ct);
        return key;
    }

    // ---------- signature ----------

    [Fact]
    public async Task Bad_svix_signature_is_400()
    {
        var wrongSecret = "whsec_" + Convert.ToBase64String("some-other-secret-key-0123456789"u8.ToArray());

        var res = await PostAsync(Deleted("user_m1"), secret: wrongSecret);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
        Assert.True(await Db().Accounts.AnyAsync(a => a.ClerkUserId == "user_m1", Ct));
    }

    [Fact]
    public async Task Missing_svix_headers_are_400()
    {
        var res = await PostAsync(Deleted("user_m1"), withHeaders: false);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
    }

    [Fact]
    public async Task A_replayed_old_timestamp_is_400()
    {
        var tenMinutesAgo = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();

        var res = await PostAsync(Deleted("user_m1"), timestamp: tenMinutesAgo);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
    }

    [Fact]
    public async Task A_signed_body_that_is_not_json_is_400()
    {
        var res = await PostAsync("not json at all");

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Events_we_do_not_handle_are_ignored_with_200()
    {
        var res = await PostAsync("""{"type":"session.created","data":{"id":"sess_1"}}""");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
    }

    // ---------- user.deleted ----------

    [Fact]
    public async Task Deleted_clerk_user_frees_their_offers()
    {
        var (opening, offers) = await PostOpeningAsync();
        Assert.Equal(Ada, Assert.Single(offers).MemberId);
        var proof = await AddProofAsync(Ada);
        Mailer.Clear();

        var res = await PostAsync(Deleted("user_m1"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = Db();
        Assert.False(await db.Members.AnyAsync(m => m.Id == Ada, Ct));
        Assert.False(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_m1", Ct));
        Assert.False(await db.Credentials.AnyAsync(c => c.MemberId == Ada, Ct));
        Assert.Null(Storage.Get(proof));
        // The line moved on at once: the next person holds the offer and was emailed.
        var line = await db.QueueEntries.AsNoTracking().Where(q => q.OpeningId == opening).ToListAsync(Ct);
        var held = Assert.Single(line);
        Assert.Equal((Bo, QueueState.Offered), (held.MemberId, held.State));
        Assert.Equal(["m2@example.test"], Assert.Single(Mailer.Sent).To);
        // Other people are untouched.
        Assert.True(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_m2", Ct));
        Assert.True(await db.AuditLog.AnyAsync(a => a.Action == "account.delete", Ct));
    }

    [Fact]
    public async Task A_deleted_member_with_a_buyout_is_anonymised_and_keeps_the_buyout()
    {
        var (opening, _) = await PostOpeningAsync();
        var proof = await AddProofAsync(Ada);
        await AddBuyoutAsync(Ada);

        var res = await PostAsync(Deleted("user_m1"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = Db();
        var member = await db.Members.AsNoTracking().Include(m => m.Skills).Include(m => m.Credentials).SingleAsync(m => m.Id == Ada, Ct);
        Assert.Equal("Deleted member", member.Name);
        Assert.Equal($"deleted+{Ada}@invalid", member.Email);
        Assert.Equal("", member.Phone);
        Assert.Equal("", member.Headline);
        Assert.Equal("", member.About);
        Assert.Equal("", member.ReferredBy);
        Assert.Empty(member.Groups);
        Assert.Empty(member.Skills);
        Assert.Empty(member.Credentials);
        Assert.Null(Storage.Get(proof));
        Assert.False(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_m1", Ct));
        Assert.Equal(1, await db.Buyouts.CountAsync(b => b.MemberId == Ada, Ct));
        // Their offer was passed on, and they are not offered anything again.
        var held = Assert.Single(await db.QueueEntries.AsNoTracking().Where(q => q.OpeningId == opening && q.State == QueueState.Offered).ToListAsync(Ct));
        Assert.Equal(Bo, held.MemberId);
        Assert.Equal(MemberStatus.Paused, member.Status);
    }

    [Fact]
    public async Task An_anonymised_member_who_was_hired_stays_hired()
    {
        await AddBuyoutAsync(Ada);
        await using (var db = Db())
        {
            await db.Members.Where(m => m.Id == Ada).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MemberStatus.Hired), Ct);
        }

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        Assert.Equal(MemberStatus.Hired, await Db().Members.Where(m => m.Id == Ada).Select(m => m.Status).SingleAsync(Ct));
    }

    [Fact]
    public async Task Deleting_the_same_or_an_unknown_user_again_is_a_200_no_op()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_never_seen"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("""{"type":"user.deleted","data":{"id":null}}""")).StatusCode);
        Assert.Equal(1, await Db().Members.CountAsync(Ct));
    }

    [Fact]
    public async Task A_deleted_employer_without_buyouts_goes_with_its_openings_and_the_line_is_freed()
    {
        var (opening, _) = await PostOpeningAsync();

        var res = await PostAsync(Deleted("user_boss"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = Db();
        Assert.False(await db.Employers.AnyAsync(Ct));
        Assert.False(await db.Openings.AnyAsync(o => o.Id == opening, Ct));
        Assert.False(await db.QueueEntries.AnyAsync(Ct));
        Assert.False(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_boss", Ct));
        Assert.Equal(2, await db.Members.CountAsync(Ct));
    }

    [Fact]
    public async Task A_deleted_employer_with_a_buyout_is_anonymised_and_its_openings_are_closed()
    {
        var (opening, _) = await PostOpeningAsync();
        await AddBuyoutAsync(Ada);

        var res = await PostAsync(Deleted("user_boss"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = Db();
        var employer = await db.Employers.AsNoTracking().SingleAsync(Ct);
        Assert.Equal("Deleted employer", employer.Name);
        Assert.Equal("", employer.Contact);
        Assert.Equal($"deleted+{EmployerId}@invalid", employer.Email);
        Assert.False(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_boss", Ct));
        Assert.Equal(OpeningStatus.Closed, await db.Openings.Where(o => o.Id == opening).Select(o => o.Status).SingleAsync(Ct));
        Assert.Equal(1, await db.Buyouts.CountAsync(Ct));
        Assert.DoesNotContain(await db.QueueEntries.AsNoTracking().ToListAsync(Ct), q => q.State == QueueState.Offered);
    }

    // ---------- user.updated ----------

    [Fact]
    public async Task Updated_primary_email_is_copied_to_the_member_and_the_employer()
    {
        var member = await PostAsync(Updated("user_m1", "idn_2", ("idn_1", "old@example.test"), ("idn_2", "New.Ada@Example.test")));
        var employer = await PostAsync(Updated("user_boss", "idn_9", ("idn_9", "boss.new@example.test")));

        Assert.Equal(HttpStatusCode.OK, member.StatusCode);
        Assert.Equal(HttpStatusCode.OK, employer.StatusCode);
        await using var db = Db();
        Assert.Equal("New.Ada@Example.test", await db.Members.Where(m => m.Id == Ada).Select(m => m.Email).SingleAsync(Ct));
        Assert.Equal("boss.new@example.test", await db.Employers.Select(e => e.Email).SingleAsync(Ct));
    }

    [Fact]
    public async Task An_update_that_does_not_change_the_primary_email_writes_nothing()
    {
        // Same address in another case, and an update where only a secondary address changed.
        await PostAsync(Updated("user_m1", "idn_1", ("idn_1", "M1@EXAMPLE.TEST")));
        await PostAsync(Updated("user_m2", "idn_1", ("idn_1", "m2@example.test"), ("idn_2", "other@example.test")));
        // No primary id, or one that points at nothing: nothing to copy.
        await PostAsync(Updated("user_m2", "idn_missing", ("idn_1", "other@example.test")));

        await using var db = Db();
        Assert.Equal("m1@example.test", await db.Members.Where(m => m.Id == Ada).Select(m => m.Email).SingleAsync(Ct));
        Assert.Equal("m2@example.test", await db.Members.Where(m => m.Id == Bo).Select(m => m.Email).SingleAsync(Ct));
    }

    [Fact]
    public async Task An_email_taken_by_someone_else_is_logged_and_answered_with_200()
    {
        var res = await PostAsync(Updated("user_m1", "idn_1", ("idn_1", "M2@example.test")));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("m1@example.test", await Db().Members.Where(m => m.Id == Ada).Select(m => m.Email).SingleAsync(Ct));
    }

    [Fact]
    public async Task Updating_an_unknown_user_is_a_200_no_op()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Updated("user_nobody", "idn_1", ("idn_1", "x@example.test")))).StatusCode);
    }

    // ---------- seed ----------

    private string WriteSeedFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"seed-{Guid.NewGuid():N}.json");
        var employer = new Employer(Fixtures.Id(900), "Sample Hotels", "Dana", "dana@sample.test", Location.Toronto, Fixtures.Now.AddDays(-200));
        var members = new[]
        {
            Fixtures.Member(m => m with
            {
                Id = Fixtures.Id(901), Email = "sam@sample.test", Name = "Sam Sample", Plan = MembershipId.Volunteer,
                Credentials = [Fixtures.Credential("Food Handler Certificate") with { Id = Fixtures.Id(950) }],
                Placements = [new Placement(Fixtures.Id(960), Guid.Empty, "Cook", "Past Hotels", Fixtures.Today.AddDays(-90), Fixtures.Today.AddDays(-60), true, false)],
            }),
            Fixtures.Member(m => m with { Id = Fixtures.Id(902), Email = "kai@sample.test", Name = "Kai Sample" }),
        };
        var openings = new[] { Fixtures.Opening(o => o with { Id = Fixtures.Id(910), EmployerId = employer.Id, Pay = new Pay(2200, PayPeriod.Hour), Queue = [] }) };
        var buyouts = new[]
        {
            new Buyout(Fixtures.Id(920), Fixtures.Id(902), employer.Id, null, "Cook", 150000, "Join us", BuyoutStatus.Offered, Fixtures.Now.AddDays(-1), null, null),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(new { members, employers = new[] { employer }, openings, buyouts }, Json.Options));
        return path;
    }

    private async Task<(int Code, string Output)> SeedAsync(WebApplicationFactory<Program> app, string path)
    {
        var output = new StringWriter();
        var code = await Seed.RunAsync(app.Services, ["seed", path], output, Ct);
        return (code, output.ToString());
    }

    [Fact]
    public async Task Seed_refuses_production()
    {
        var path = WriteSeedFile();
        using var production = _app.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["RAILWAY_ENVIRONMENT_NAME"] = "production" })));

        var (code, output) = await SeedAsync(production, path);

        Assert.NotEqual(0, code);
        Assert.Contains("production", output);
        await using var db = Db();
        Assert.False(await db.Openings.AnyAsync(Ct));
        Assert.False(await db.Members.AnyAsync(m => m.Email.EndsWith("@sample.test"), Ct));
        File.Delete(path);
    }

    [Fact]
    public async Task Seed_inserts_people_and_runs_the_lines_without_emailing_anyone()
    {
        var path = WriteSeedFile();

        var (code, output) = await SeedAsync(_app, path);

        Assert.Equal(0, code);
        await using var db = Db();
        var sam = await db.Members.AsNoTracking().Include(m => m.Credentials).Include(m => m.Placements).Include(m => m.Skills).SingleAsync(m => m.Id == Fixtures.Id(901), Ct);
        Assert.Equal("Sam Sample", sam.Name);
        Assert.Equal(MembershipId.Volunteer, sam.Plan);
        Assert.Single(sam.Credentials);
        Assert.Null(Assert.Single(sam.Placements).OpeningId);
        Assert.Single(sam.Skills);
        Assert.Equal(2200, await db.Openings.Where(o => o.Id == Fixtures.Id(910)).Select(o => o.PayAmount).SingleAsync(Ct));
        Assert.Equal(150000, await db.Buyouts.Where(b => b.Id == Fixtures.Id(920)).Select(b => b.AmountCents).SingleAsync(Ct));
        // Sample people cannot sign in, and the lines were built and the first offer made.
        Assert.False(await db.Accounts.AnyAsync(a => a.MemberId == Fixtures.Id(901) || a.MemberId == Fixtures.Id(902) || a.EmployerId == Fixtures.Id(900), Ct));
        Assert.NotEmpty(await db.QueueEntries.Where(q => q.OpeningId == Fixtures.Id(910)).ToListAsync(Ct));
        Assert.Contains(await db.QueueEntries.Where(q => q.OpeningId == Fixtures.Id(910)).ToListAsync(Ct), q => q.State == QueueState.Offered);
        Assert.Empty(Mailer.Sent);
        Assert.Contains("seeded", output, StringComparison.OrdinalIgnoreCase);
        File.Delete(path);
    }

    [Fact]
    public async Task Seeding_twice_does_not_duplicate_anything()
    {
        var path = WriteSeedFile();
        await SeedAsync(_app, path);
        await using (var db = Db())
        {
            await db.Members.Where(m => m.Id == Fixtures.Id(901)).ExecuteUpdateAsync(s => s.SetProperty(m => m.Headline, "Edited since"), Ct);
        }

        var (code, _) = await SeedAsync(_app, path);

        Assert.Equal(0, code);
        await using var after = Db();
        Assert.Equal(4, await after.Members.CountAsync(Ct));
        Assert.Equal(2, await after.Members.CountAsync(m => m.Email.EndsWith("@sample.test"), Ct));
        Assert.Equal(2, await after.Employers.CountAsync(Ct));
        Assert.Equal(1, await after.Openings.CountAsync(Ct));
        Assert.Equal(1, await after.Buyouts.CountAsync(b => b.Id == Fixtures.Id(920), Ct));
        Assert.Equal(1, await after.Credentials.CountAsync(c => c.Id == Fixtures.Id(950), Ct));
        Assert.Equal("Edited since", await after.Members.Where(m => m.Id == Fixtures.Id(901)).Select(m => m.Headline).SingleAsync(Ct));
        Assert.Empty(Mailer.Sent);
        File.Delete(path);
    }

    [Fact]
    public async Task Seed_without_a_readable_file_exits_non_zero()
    {
        var (code, output) = await SeedAsync(_app, "/no/such/seed.json");

        Assert.NotEqual(0, code);
        Assert.Contains("seed", output, StringComparison.OrdinalIgnoreCase);
    }
}
