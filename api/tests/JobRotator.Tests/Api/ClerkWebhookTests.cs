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
                // Finished joining: signed, with a confirmed number of their own.
                AgreementVersion = SampleAgreement.Version,
                AgreementName = "Test Member",
                AgreementSignedAt = Fixtures.Now,
                PhoneE164 = TestJoining.NextE164(),
                PhoneVerifiedAt = Fixtures.Now,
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

    private Task<HttpResponseMessage> PostAsync(string body, string? secret = null, long? timestamp = null, bool withHeaders = true, WebApplicationFactory<Program>? app = null)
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
        return (app ?? _app).CreateClient().SendAsync(request, Ct);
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

    // ---------- the users table ----------

    private static string Person(string type, string clerkId, string? first, string? last, string email, long updatedAt) => JsonSerializer.Serialize(new
    {
        type,
        data = new
        {
            id = clerkId, first_name = first, last_name = last, created_at = 1_700_000_000_000, updated_at = updatedAt,
            primary_email_address_id = "idn_1", email_addresses = new[] { new { id = "idn_1", email_address = email } },
        },
    });

    [Fact]
    public async Task Signing_up_puts_the_persons_name_in_the_users_table()
    {
        var body = Person("user.created", "user_new", "Maya", "Clarke", "maya@example.test", 1_700_000_000_000);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(body)).StatusCode);
        await PostAsync(body); // Clerk retries

        var user = await Db().Users.SingleAsync(Ct);
        Assert.Equal(("user_new", "Maya Clarke", "maya@example.test"), (user.ClerkUserId, user.Name, user.Email));
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000), user.SignedUpAt);
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
    }

    [Fact]
    public async Task A_new_name_is_copied_but_a_late_event_or_an_empty_name_is_not()
    {
        await PostAsync(Person("user.updated", "user_new", "Maya", "Clarke-Reid", "maya@example.test", 1_700_000_500_000));
        await PostAsync(Person("user.created", "user_new", "Maya", "Clarke", "maya@example.test", 1_700_000_000_000));
        Assert.Equal("Maya Clarke-Reid", (await Db().Users.SingleAsync(Ct)).Name);

        await PostAsync(Person("user.updated", "user_new", null, null, "maya.new@example.test", 1_700_000_900_000));
        var user = await Db().Users.SingleAsync(Ct);
        Assert.Equal(("Maya Clarke-Reid", "maya.new@example.test"), (user.Name, user.Email));
    }

    [Fact]
    public async Task Deleting_a_sign_in_removes_the_user_even_without_a_profile()
    {
        await PostAsync(Person("user.created", "user_new", "Maya", "Clarke", "maya@example.test", 1_700_000_000_000));
        await PostAsync(Person("user.created", "user_m1", "Ada", "Test", "m1@example.test", 1_700_000_000_000));

        await PostAsync(Deleted("user_new"));
        await PostAsync(Deleted("user_m1"));

        Assert.Empty(await Db().Users.ToListAsync(Ct));
    }

    private async Task<string> AddResumeAsync(Guid memberId)
    {
        var key = $"resume/{memberId}/{Guid.NewGuid():N}";
        await Storage.PutAsync(key, new MemoryStream("%PDF-1.4 resume"u8.ToArray()), "application/pdf", Ct);
        await using var db = Db();
        await db.Members.Where(m => m.Id == memberId).ExecuteUpdateAsync(set => set
            .SetProperty(m => m.ResumeKey, key).SetProperty(m => m.ResumeName, "ada.pdf").SetProperty(m => m.ResumeUploadedAt, Fixtures.Now), Ct);
        return key;
    }

    // ---------- user.deleted ----------

    [Fact]
    public async Task Deleted_clerk_user_frees_their_offers()
    {
        var (opening, offers) = await PostOpeningAsync();
        Assert.Equal(Ada, Assert.Single(offers).MemberId);
        var proof = await AddProofAsync(Ada);
        var resume = await AddResumeAsync(Ada);
        Mailer.Clear();

        var res = await PostAsync(Deleted("user_m1"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = Db();
        Assert.False(await db.Members.AnyAsync(m => m.Id == Ada, Ct));
        Assert.False(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_m1", Ct));
        Assert.False(await db.Credentials.AnyAsync(c => c.MemberId == Ada, Ct));
        Assert.Null(Storage.Get(proof));
        Assert.Null(Storage.Get(resume));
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
    public async Task A_deleted_member_who_was_booked_is_replaced_and_the_company_is_told()
    {
        var (opening, _) = await PostOpeningAsync();
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RotationEngine>().RespondToOfferAsync(opening, Ada, true, Ct);
        }
        Mailer.Clear();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        await using var db = Db();
        var held = Assert.Single(await db.QueueEntries.AsNoTracking().Where(q => q.OpeningId == opening).ToListAsync(Ct));
        Assert.Equal((Bo, QueueState.Offered), (held.MemberId, held.State));
        Assert.Contains("The reason given: They have closed their account.", Assert.Single(Mailer.Sent, m => m.Subject.EndsWith("cannot start: Line cook cover")).Text);
        Assert.Single(Mailer.Sent, m => m.To.Contains("m2@example.test"));
    }

    [Fact]
    public async Task A_deleted_member_with_a_buyout_is_anonymised_and_keeps_the_buyout()
    {
        var (opening, _) = await PostOpeningAsync();
        var proof = await AddProofAsync(Ada);
        var resume = await AddResumeAsync(Ada);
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
        Assert.Null(Storage.Get(resume));
        Assert.Null(member.ResumeKey);
        Assert.Null(member.ResumeName);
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

    // ---------- personal data kept elsewhere ----------

    private async Task<(string Cv, string Upload)> AddApplicationAndSubmissionAsync(string email, string otherEmail)
    {
        var cv = $"cv/{Guid.NewGuid()}.pdf";
        var upload = $"forms/{Guid.NewGuid()}.pdf";
        foreach (var key in new[] { cv, upload, "cv/someone-else.pdf" })
            await Storage.PutAsync(key, new MemoryStream("%PDF-1.4 x"u8.ToArray()), "application/pdf", Ct);
        await using var db = Db();
        db.Applications.Add(new ApplicationEntity { Id = Guid.NewGuid(), JobId = "j1", Name = "Member1", Email = email.ToUpperInvariant(), Phone = "1", CoverNote = "hi", CvKey = cv, BuiltCv = """{"name":"x"}""", CreatedAt = Fixtures.Now });
        db.Applications.Add(new ApplicationEntity { Id = Guid.NewGuid(), JobId = "j1", Name = "Other", Email = otherEmail, Phone = "2", CoverNote = "yo", CvKey = "cv/someone-else.pdf", CreatedAt = Fixtures.Now });
        db.Submissions.Add(new SubmissionEntity { Id = Guid.NewGuid(), Kind = "talent", Payload = JsonSerializer.Serialize(new { email = email, name = "M" }), FileKey = upload, CreatedAt = Fixtures.Now });
        db.Submissions.Add(new SubmissionEntity { Id = Guid.NewGuid(), Kind = "contact", Payload = JsonSerializer.Serialize(new { email = otherEmail }), CreatedAt = Fixtures.Now });
        await db.SaveChangesAsync(Ct);
        return (cv, upload);
    }

    [Fact]
    public async Task A_deleted_member_takes_their_applications_and_form_submissions_and_files_with_them()
    {
        var (cv, upload) = await AddApplicationAndSubmissionAsync("m1@example.test", "m2@example.test");

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        await using var db = Db();
        Assert.Equal("m2@example.test", (await db.Applications.SingleAsync(Ct)).Email);
        Assert.Equal("contact", (await db.Submissions.SingleAsync(Ct)).Kind);
        Assert.Null(Storage.Get(cv));
        Assert.Null(Storage.Get(upload));
        Assert.NotNull(Storage.Get("cv/someone-else.pdf"));
    }

    [Fact]
    public async Task An_anonymised_member_and_a_deleted_employer_lose_theirs_too()
    {
        var (cv, upload) = await AddApplicationAndSubmissionAsync("m1@example.test", "boss@example.test");
        await AddBuyoutAsync(Ada);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        await using (var db = Db())
        {
            Assert.Equal("boss@example.test", (await db.Applications.SingleAsync(Ct)).Email);
            Assert.Equal("contact", (await db.Submissions.SingleAsync(Ct)).Kind);
        }
        Assert.Null(Storage.Get(cv));
        Assert.Null(Storage.Get(upload));

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_boss"))).StatusCode);
        await using var after = Db();
        Assert.False(await after.Applications.AnyAsync(Ct));
        Assert.False(await after.Submissions.AnyAsync(Ct));
        Assert.Null(Storage.Get("cv/someone-else.pdf"));
    }

    [Fact]
    public async Task A_retry_after_a_failed_file_delete_finishes_the_job()
    {
        var storage = new FlakyStorage();
        using var flaky = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IStorage>(storage)));
        var proof = $"proofs/{Guid.NewGuid()}.pdf";
        var cv = $"cv/{Guid.NewGuid()}.pdf";
        foreach (var key in new[] { proof, cv }) await storage.PutAsync(key, new MemoryStream("%PDF-1.4"u8.ToArray()), "application/pdf", Ct);
        await using (var db = Db())
        {
            db.Credentials.Add(new CredentialEntity { Id = Guid.NewGuid(), MemberId = Ada, Kind = CredentialKind.Certificate, Name = "X", Issuer = "Y", Year = "2025", ProofKey = proof, ProofName = "p.pdf", ProofType = "application/pdf", ProofSize = 8, UploadedAt = Fixtures.Now });
            db.Applications.Add(new ApplicationEntity { Id = Guid.NewGuid(), JobId = "j", Name = "A", Email = "m1@example.test", CvKey = cv, CreatedAt = Fixtures.Now });
            await db.SaveChangesAsync(Ct);
        }
        // The second delete fails once: one file is gone, one is not, and no row has been touched.
        storage.FailOnCall = 2;

        var first = await PostAsync(Deleted("user_m1"), app: flaky);

        Assert.Equal(HttpStatusCode.InternalServerError, first.StatusCode);
        Assert.Equal(1, storage.Count);
        await using (var db = Db())
        {
            Assert.True(await db.Members.AnyAsync(m => m.Id == Ada, Ct));
            Assert.True(await db.Credentials.AnyAsync(Ct));
            Assert.True(await db.Applications.AnyAsync(Ct));
        }

        var retry = await PostAsync(Deleted("user_m1"), app: flaky);

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(0, storage.Count);
        await using var after = Db();
        Assert.False(await after.Members.AnyAsync(m => m.Id == Ada, Ct));
        Assert.False(await after.Applications.AnyAsync(Ct));
    }

    // ---------- Stripe ----------

    private async Task AddSubscriptionAsync(Guid memberId, string status)
    {
        await using var db = Db();
        db.Subscriptions.Add(new SubscriptionEntity { MemberId = memberId, Plan = MembershipId.Standard, StripeCustomerId = "cus_1", StripeSubscriptionId = "sub_1", Status = status });
        await db.SaveChangesAsync(Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_members_active_subscription_is_cancelled_at_stripe(bool hasBuyout)
    {
        var stripe = _app.Services.GetRequiredService<FakeStripeGateway>();
        stripe.Clear();
        await AddSubscriptionAsync(Ada, "active");
        if (hasBuyout) await AddBuyoutAsync(Ada);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);

        Assert.Equal(["sub_1"], stripe.CancelledSubscriptions);
        Assert.False(await Db().Subscriptions.AnyAsync(Ct));
    }

    [Fact]
    public async Task A_deleted_member_is_removed_even_when_payments_are_not_set_up()
    {
        await AddSubscriptionAsync(Ada, "active");
        using var off = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IStripeGateway, DisabledStripeGateway>()));

        var res = await PostAsync(Deleted("user_m1"), app: off);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.False(await Db().Members.AnyAsync(m => m.Id == Ada, Ct));
    }

    [Fact]
    public async Task An_already_cancelled_or_missing_subscription_is_not_cancelled_again()
    {
        var stripe = _app.Services.GetRequiredService<FakeStripeGateway>();
        stripe.Clear();
        await AddSubscriptionAsync(Ada, "canceled");

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m2"))).StatusCode);

        Assert.Empty(stripe.CancelledSubscriptions);
    }

    [Fact]
    public async Task When_stripe_fails_nothing_changes_and_clerk_is_told_to_retry()
    {
        var stripe = _app.Services.GetRequiredService<FakeStripeGateway>();
        stripe.Clear();
        var (opening, _) = await PostOpeningAsync();
        await AddSubscriptionAsync(Ada, "active");
        stripe.Down = true;

        var res = await PostAsync(Deleted("user_m1"));

        Assert.False(res.IsSuccessStatusCode);
        await using (var db = Db())
        {
            Assert.True(await db.Members.AnyAsync(m => m.Id == Ada, Ct));
            Assert.True(await db.Accounts.AnyAsync(a => a.ClerkUserId == "user_m1", Ct));
            Assert.Equal(MemberStatus.Available, await db.Members.Where(m => m.Id == Ada).Select(m => m.Status).SingleAsync(Ct));
            Assert.Equal(Ada, await db.QueueEntries.Where(q => q.OpeningId == opening && q.State == QueueState.Offered).Select(q => q.MemberId).SingleAsync(Ct));
        }

        stripe.Down = false;
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"))).StatusCode);
        Assert.Equal(["sub_1"], stripe.CancelledSubscriptions);
        Assert.False(await Db().Members.AnyAsync(m => m.Id == Ada, Ct));
    }

    [Fact]
    public async Task A_retry_after_the_cancel_succeeded_does_not_cancel_again()
    {
        var storage = new FlakyStorage();
        using var flaky = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IStorage>(storage)));
        var stripe = flaky.Services.GetRequiredService<FakeStripeGateway>();
        var proof = $"proofs/{Guid.NewGuid()}.pdf";
        await storage.PutAsync(proof, new MemoryStream("%PDF-1.4"u8.ToArray()), "application/pdf", Ct);
        await AddSubscriptionAsync(Ada, "active");
        await using (var db = Db())
        {
            db.Credentials.Add(new CredentialEntity { Id = Guid.NewGuid(), MemberId = Ada, Kind = CredentialKind.Certificate, Name = "X", Issuer = "Y", Year = "2025", ProofKey = proof, ProofName = "p.pdf", ProofType = "application/pdf", ProofSize = 8, UploadedAt = Fixtures.Now });
            await db.SaveChangesAsync(Ct);
        }
        // Stripe cancels, then the file delete fails.
        storage.FailOnCall = 1;

        Assert.Equal(HttpStatusCode.InternalServerError, (await PostAsync(Deleted("user_m1"), app: flaky)).StatusCode);

        Assert.Equal(["sub_1"], stripe.CancelledSubscriptions);
        Assert.Equal("canceled", await Db().Subscriptions.Select(s => s.Status).SingleAsync(Ct));

        // A second cancel would throw "already canceled"; the retry must not make one.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Deleted("user_m1"), app: flaky)).StatusCode);
        Assert.Equal(["sub_1"], stripe.CancelledSubscriptions);
        Assert.False(await Db().Members.AnyAsync(m => m.Id == Ada, Ct));
        Assert.Equal(0, storage.Count);
    }

    // ---------- setup mistakes ----------

    [Fact]
    public async Task A_malformed_webhook_secret_is_a_503_like_a_missing_one()
    {
        using var bad = _app.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["CLERK_WEBHOOK_SECRET"] = "not a valid secret!" })));
        var res = await PostAsync(Deleted("user_m1"), app: bad);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        Assert.Equal(2, await Db().Members.CountAsync(Ct));
    }

    /// <summary>Memory storage whose Nth delete throws once.</summary>
    private sealed class FlakyStorage : IStorage
    {
        private readonly MemoryStorage _inner = new();
        private int _deletes;

        public int FailOnCall { get; set; }
        public int Count => _inner.Count;

        public Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) => _inner.PutAsync(key, content, contentType, ct);
        public Task<StoredFile?> OpenAsync(string key, CancellationToken ct) => _inner.OpenAsync(key, ct);

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            if (++_deletes == FailOnCall) throw new IOException("storage is down");
            return _inner.DeleteAsync(key, ct);
        }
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
        var openings = new[] { Fixtures.Opening(o => o with { Id = Fixtures.Id(910), EmployerId = employer.Id, Pay = new Pay(2200, PayPeriod.Hour), Queue = [], Decisions = [new Decision(Fixtures.Id(902), true, Fixtures.Now)] }) };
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
        // They come with their signature, or none of them could ever be in line.
        Assert.Equal(2, await db.AgreementSignatures.CountAsync(x => x.MemberId == Fixtures.Id(901) || x.MemberId == Fixtures.Id(902), Ct));
        Assert.True(await db.QueueEntries.AnyAsync(q => q.OpeningId == Fixtures.Id(910) && (q.MemberId == Fixtures.Id(901) || q.MemberId == Fixtures.Id(902)), Ct));
        Assert.Equal(Fixtures.Id(902), Assert.Single(await db.LineDecisions.Where(d => d.OpeningId == Fixtures.Id(910)).ToListAsync(Ct)).MemberId);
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
