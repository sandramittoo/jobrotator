using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class BuyoutsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Acme = Fixtures.Id(200);
    private static readonly Guid Rival = Fixtures.Id(201);
    private static readonly Guid AcmeOpening = Fixtures.Id(110);
    private static readonly Guid RivalOpening = Fixtures.Id(111);
    private static readonly Guid Ada = Fixtures.Id(1);
    private static readonly Guid Bob = Fixtures.Id(2);

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private AppDbContext NewDb() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    /// <summary>
    /// Two employers (Acme and Rival) with a filled opening each, and Ada, who worked Acme's opening (so she was
    /// placed with Acme and not with Rival). Bob has never been placed. Everyone has a sign-in: user_acme, user_rival, user_ada, user_bob.
    /// </summary>
    private async Task SeedAsync(MemberStatus ada = MemberStatus.Placed)
    {
        await using var db = NewDb();
        foreach (var (id, name) in new[] { (Acme, "Acme Kitchen"), (Rival, "Rival Kitchen") })
            db.Employers.Add(new EmployerEntity { Id = id, Name = name, Contact = "Boss", Email = $"{name[..4]}@example.test", Location = Location.Toronto, Joined = Fixtures.Now });
        foreach (var (id, employer) in new[] { (AcmeOpening, Acme), (RivalOpening, Rival) })
            db.Openings.Add(Opening(id, employer, "Line cook cover", OpeningStatus.Filled));
        foreach (var (id, name, status, joined) in new[] { (Ada, "Ada Member", ada, -50), (Bob, "Bob Member", MemberStatus.Available, -40) })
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
                Email = $"{name[..3].ToLowerInvariant()}@example.test",
                Location = Location.Toronto,
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = MembershipId.Standard,
                Status = status,
                Joined = Fixtures.Now.AddDays(joined),
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
        db.Placements.Add(new PlacementEntity
        {
            Id = Guid.NewGuid(),
            MemberId = Ada,
            OpeningId = AcmeOpening,
            Title = "Line cook cover",
            EmployerName = "Acme Kitchen",
            Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-20),
            End = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-18),
        });
        foreach (var (clerk, role, member, employer) in new (string, Role, Guid?, Guid?)[]
                 { ("user_acme", Role.Employer, null, Acme), ("user_rival", Role.Employer, null, Rival), ("user_ada", Role.Member, Ada, null), ("user_bob", Role.Member, Bob, null), ("user_root", Role.Admin, null, null) })
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerk, Role = role, MemberId = member, EmployerId = employer, CreatedAt = Fixtures.Now });
        await db.SaveChangesAsync(Ct);
    }

    private static OpeningEntity Opening(Guid id, Guid employer, string title, OpeningStatus status) => new()
    {
        Id = id,
        EmployerId = employer,
        Title = title,
        Field = Category.Culinary,
        Kind = WorkKind.Cover,
        Location = Location.Toronto,
        Workplace = Workplace.OnSite,
        Hours = OpeningHours.Full,
        Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
        Spots = 1,
        Status = status,
        Posted = Fixtures.Now,
        Origin = Origin.Posted,
        PayAmount = 2000,
        PayPeriod = PayPeriod.Hour,
    };

    private Task<HttpResponseMessage> Offer(string employer, Guid memberId, long? amount = 150000, Guid? openingId = null, string role = "Sous chef") =>
        As(employer).PostAsJsonAsync("/v1/me/buyouts", new { memberId, openingId, role, amount, message = "We loved working with you." }, Ct);

    private async Task<Guid> OfferOk(string employer, Guid memberId)
    {
        var res = await Offer(employer, memberId);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Body(res)).GetProperty("buyout").GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Offering_a_buyout_emails_the_member_and_a_mail_failure_does_not_undo_it()
    {
        await SeedAsync();

        var id = await OfferOk("user_acme", Ada);

        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.Equal(["ada@example.test"], mail.To);
        Assert.Equal("Acme Kitchen would like to hire you", mail.Subject);
        Assert.Contains("Sous chef", mail.Text);
        Assert.Contains("$1,500", mail.Text);
        Assert.Contains("We loved working with you.", mail.Text);
        Assert.Contains("https://jobrotator.test/account", mail.Html);
        Assert.DoesNotContain('\u2014', mail.Html + mail.Text + mail.Subject);

        // With mail down, the second employer's offer still saves.
        await using (var db = NewDb())
        {
            db.Placements.Add(new PlacementEntity
            {
                Id = Guid.NewGuid(),
                MemberId = Bob,
                OpeningId = AcmeOpening,
                Title = "Line cook cover",
                EmployerName = "Acme Kitchen",
                Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-20),
                End = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-18),
            });
            await db.SaveChangesAsync(Ct);
        }
        using var failing = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, ThrowingMailer>()));
        var res = await failing.CreateClient().SignedInAs("user_acme").PostAsJsonAsync("/v1/me/buyouts",
            new { memberId = Bob, role = "Cook", amount = 100000, message = "" }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal(BuyoutStatus.Offered, (await RowAsync((await Body(res)).GetProperty("buyout").GetProperty("id").GetGuid())).Status);
        Assert.NotEqual(Guid.Empty, id);
    }

    private sealed class ThrowingMailer : IMailer
    {
        public Task SendAsync(MailMessage m, CancellationToken ct) => throw new InvalidOperationException("mail is down");
    }

    private Task<HttpResponseMessage> Answer(string member, Guid id, bool accept) =>
        As(member).PostAsJsonAsync($"/v1/me/buyouts/{id}", new { accept }, Ct);

    private async Task<BuyoutEntity> RowAsync(Guid id)
    {
        await using var db = NewDb();
        return await db.Buyouts.AsNoTracking().SingleAsync(b => b.Id == id, Ct);
    }

    [Fact]
    public async Task Employer_can_only_buy_out_people_placed_with_them()
    {
        await SeedAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await Offer("user_acme", Bob)).StatusCode);     // never placed
        Assert.Equal(HttpStatusCode.NotFound, (await Offer("user_rival", Ada)).StatusCode);    // placed, but not with Rival
        Assert.Equal(HttpStatusCode.NotFound, (await Offer("user_acme", Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Offer("user_acme", Ada, openingId: RivalOpening)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Offer("user_ada", Ada)).StatusCode);
        await using (var db = NewDb()) Assert.Empty(await db.Buyouts.ToListAsync(Ct));

        var res = await Offer("user_acme", Ada, openingId: AcmeOpening);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var buyout = (await Body(res)).GetProperty("buyout");
        Assert.Equal(150000, buyout.GetProperty("amount").GetInt64());
        Assert.Equal("offered", buyout.GetProperty("status").GetString());
        Assert.Equal(Acme, buyout.GetProperty("employerId").GetGuid());
        Assert.Equal("Ada", buyout.GetProperty("memberName").GetString());
        Assert.False(buyout.TryGetProperty("email", out _));

        // One live offer at a time from the same employer.
        Assert.Equal(HttpStatusCode.Conflict, (await Offer("user_acme", Ada)).StatusCode);
    }

    [Fact]
    public async Task Offer_is_checked_before_it_is_stored()
    {
        await SeedAsync();

        foreach (var (amount, message) in new (long?, string)[] { (null, "Enter an amount."), (0, "Enter an amount above zero."), (-5, "The amount cannot be negative."), (10_000_001, "Keep the buyout at 100,000 dollars or less.") })
        {
            var res = await Offer("user_acme", Ada, amount);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            Assert.Equal(message, (await Body(res)).GetProperty("errors").GetProperty("amount").GetString());
        }
        var blank = await Offer("user_acme", Ada, role: "  ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blank.StatusCode);
        Assert.True((await Body(blank)).GetProperty("errors").TryGetProperty("role", out _));
        var longNote = await As("user_acme").PostAsJsonAsync("/v1/me/buyouts", new { memberId = Ada, role = "Sous chef", amount = 100, message = new string('x', 501) }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, longNote.StatusCode);
        Assert.True((await Body(longNote)).GetProperty("errors").TryGetProperty("message", out _));
        var top = await Offer("user_acme", Ada, 10_000_000);
        Assert.Equal(HttpStatusCode.Created, top.StatusCode);
    }

    [Fact]
    public async Task A_hired_member_cannot_be_offered_another_buyout()
    {
        await SeedAsync(ada: MemberStatus.Hired);

        Assert.Equal(HttpStatusCode.Conflict, (await Offer("user_acme", Ada)).StatusCode);
    }

    [Fact]
    public async Task Accepting_hires_and_frees_their_offers()
    {
        await SeedAsync(ada: MemberStatus.Available);
        var held = Guid.Parse("00000000-0000-0000-0000-000000000112");
        await using (var db = NewDb())
        {
            db.Openings.Add(Opening(held, Rival, "Dishwasher cover", OpeningStatus.Open));
            await db.SaveChangesAsync(Ct);
        }
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<RotationEngine>().RerunAsync(Ct);
        await using (var db = NewDb())
            Assert.Equal(QueueState.Offered, (await db.QueueEntries.SingleAsync(q => q.OpeningId == held && q.MemberId == Ada, Ct)).State);
        var id = await OfferOk("user_acme", Ada);
        factory.Mailer.Clear();

        var res = await Answer("user_ada", id, accept: true);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var row = await RowAsync(id);
        Assert.Equal(BuyoutStatus.Accepted, row.Status);
        Assert.NotNull(row.RespondedAt);
        await using var check = NewDb();
        var member = await check.Members.AsNoTracking().Include(m => m.Placements).SingleAsync(m => m.Id == Ada, Ct);
        Assert.Equal(MemberStatus.Hired, member.Status);
        var placement = Assert.Single(member.Placements);
        Assert.True(placement.Hired);
        Assert.Equal(AcmeOpening, placement.OpeningId);
        var line = await check.QueueEntries.AsNoTracking().Where(q => q.OpeningId == held).ToDictionaryAsync(q => q.MemberId, q => q.State, Ct);
        Assert.Equal(QueueState.Declined, line[Ada]);
        Assert.Equal(QueueState.Offered, line[Bob]);
        Assert.Contains(factory.Mailer.Sent, m => m.To.Contains("bob@example.test"));
        // Her offers list is empty now, and both sides see the accepted buyout.
        Assert.Empty((await Body(await As("user_ada").GetAsync("/v1/me/offers", Ct))).GetProperty("offers").EnumerateArray());
        var mine = (await Body(await As("user_ada").GetAsync("/v1/me/buyouts", Ct))).GetProperty("buyouts");
        Assert.Equal("accepted", Assert.Single(mine.EnumerateArray()).GetProperty("status").GetString());
        var theirs = (await Body(await As("user_acme").GetAsync("/v1/me/buyouts", Ct))).GetProperty("buyouts");
        Assert.Equal("accepted", Assert.Single(theirs.EnumerateArray()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Declined_buyout_cannot_be_paid()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);

        // Not paid before it is accepted either.
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_root").PostAsync($"/v1/admin/buyouts/{id}/paid", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Answer("user_ada", id, accept: false)).StatusCode);

        var res = await As("user_root").PostAsync($"/v1/admin/buyouts/{id}/paid", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var row = await RowAsync(id);
        Assert.Equal((BuyoutStatus.Declined, (DateTimeOffset?)null), (row.Status, row.PaidAt));
        await using var db = NewDb();
        Assert.Equal(MemberStatus.Placed, (await db.Members.AsNoTracking().SingleAsync(m => m.Id == Ada, Ct)).Status);
    }

    [Fact]
    public async Task Admin_marks_an_accepted_buyout_paid_once()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);
        await Answer("user_ada", id, accept: true);

        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").PostAsync($"/v1/admin/buyouts/{id}/paid", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_root").PostAsync($"/v1/admin/buyouts/{Guid.NewGuid()}/paid", null, Ct)).StatusCode);
        var res = await As("user_root").PostAsync($"/v1/admin/buyouts/{id}/paid", null, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var buyout = (await Body(res)).GetProperty("buyout");
        Assert.Equal("paid", buyout.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, buyout.GetProperty("paidAt").ValueKind);
        Assert.Equal(BuyoutStatus.Paid, (await RowAsync(id)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_root").PostAsync($"/v1/admin/buyouts/{id}/paid", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Second_answer_is_409()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);
        Assert.Equal(HttpStatusCode.OK, (await Answer("user_ada", id, accept: false)).StatusCode);

        var again = await Answer("user_ada", id, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(BuyoutStatus.Declined, (await RowAsync(id)).Status);
    }

    [Fact]
    public async Task Answer_must_say_yes_or_no()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);

        var res = await As("user_ada").PostAsJsonAsync($"/v1/me/buyouts/{id}", new { }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(BuyoutStatus.Offered, (await RowAsync(id)).Status);
    }

    [Fact]
    public async Task Nobody_else_can_see_or_answer_a_buyout()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);

        Assert.Equal(HttpStatusCode.NotFound, (await Answer("user_bob", id, accept: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Answer("user_ada", Guid.NewGuid(), accept: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Answer("user_acme", id, accept: true)).StatusCode);
        Assert.Equal(BuyoutStatus.Offered, (await RowAsync(id)).Status);
        foreach (var other in new[] { "user_bob", "user_rival" })
            Assert.Empty((await Body(await As(other).GetAsync("/v1/me/buyouts", Ct))).GetProperty("buyouts").EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/v1/me/buyouts", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_root").GetAsync("/v1/me/buyouts", Ct)).StatusCode);
    }

    [Fact]
    public async Task Accepting_one_buyout_declines_the_others_waiting_on_that_member()
    {
        await SeedAsync();
        await using (var db = NewDb())
        {
            db.Placements.Add(new PlacementEntity
            {
                Id = Guid.NewGuid(),
                MemberId = Ada,
                OpeningId = RivalOpening,
                Title = "Line cook cover",
                EmployerName = "Rival Kitchen",
                Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-40),
                End = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-38),
            });
            await db.SaveChangesAsync(Ct);
        }
        var first = await OfferOk("user_acme", Ada);
        var second = await OfferOk("user_rival", Ada);

        Assert.Equal(HttpStatusCode.OK, (await Answer("user_ada", first, accept: true)).StatusCode);

        var other = await RowAsync(second);
        Assert.Equal(BuyoutStatus.Declined, other.Status);
        Assert.NotNull(other.RespondedAt);
        Assert.Equal(HttpStatusCode.Conflict, (await Answer("user_ada", second, accept: true)).StatusCode);
        await using var check = NewDb();
        var placements = await check.Placements.AsNoTracking().Where(p => p.MemberId == Ada).ToListAsync(Ct);
        Assert.Single(placements, p => p.Hired);
    }

    [Fact]
    public async Task A_member_already_hired_cannot_accept_another_buyout()
    {
        await SeedAsync();
        var id = await OfferOk("user_acme", Ada);
        await using (var db = NewDb())
        {
            await db.Members.Where(m => m.Id == Ada).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MemberStatus.Hired), Ct);
        }

        var res = await Answer("user_ada", id, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal(BuyoutStatus.Offered, (await RowAsync(id)).Status);
        await using var check = NewDb();
        Assert.DoesNotContain(await check.Placements.AsNoTracking().Where(p => p.MemberId == Ada).ToListAsync(Ct), p => p.Hired);
    }

    [Fact]
    public async Task The_database_refuses_a_second_live_buyout_for_the_same_pair()
    {
        await SeedAsync();
        var first = await OfferOk("user_acme", Ada);
        BuyoutEntity Another() => new()
        {
            Id = Guid.NewGuid(),
            MemberId = Ada,
            EmployerId = Acme,
            Role = "Cook",
            AmountCents = 100,
            Status = BuyoutStatus.Offered,
            CreatedAt = Fixtures.Now,
        };

        await using (var db = NewDb())
        {
            db.Buyouts.Add(Another());
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }

        // A declined one no longer counts, so a fresh offer is allowed.
        await Answer("user_ada", first, accept: false);
        await using var again = NewDb();
        again.Buyouts.Add(Another());
        await again.SaveChangesAsync(Ct);
    }
}
