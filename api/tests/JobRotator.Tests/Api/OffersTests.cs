using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class OffersTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly WebApplicationFactory<Program> _app;

    /// <summary>The same app as every other test, but with a clock the test can move.</summary>
    public OffersTests(ApiFactory factory, PostgresFixture postgres)
    {
        _factory = factory;
        _postgres = postgres;
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask InitializeAsync()
    {
        await _postgres.ResetAsync();
        _app.Services.GetRequiredService<FakeClerkClient>().Clear();
        Mailer.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();

    private HttpClient As(string clerkId) => _app.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    /// <summary>Joins through the API and finishes joining: Clerk vouches for the email and phone, and the agreement is signed.</summary>
    private async Task JoinAs(string clerkId, string email)
    {
        var phone = TestJoining.NextPhone();
        _app.Services.GetRequiredService<FakeClerkClient>().Vouch(clerkId, email, phone);
        var res = await As(clerkId).PostAsJsonAsync("/v1/members", new
        {
            name = "Ada Member",
            email,
            phone,
            location = "Toronto",
            anyLocation = false,
            headline = "Line cook",
            about = "Ready for cover shifts.",
            skills = new[] { new { field = "Culinary", title = "Line cook", years = 5 } },
            kinds = new[] { "cover" },
            hours = "either",
            availableFrom = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            groups = Array.Empty<string>(),
            referredBy = "",
            plan = "standard",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        await As(clerkId).SignAgreementAsync("Ada Member", Ct);
    }

    /// <summary>An open Culinary opening in Toronto, ten days out, for members to line up behind.</summary>
    private async Task<Guid> OpenOpeningAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var employerId = Guid.NewGuid();
        var openingId = Guid.NewGuid();
        db.Employers.Add(new EmployerEntity { Id = employerId, Name = "Lumen Kitchens", Contact = "Sam", Email = "sam@example.test", Location = Location.Toronto, Joined = _clock.GetUtcNow() });
        db.Openings.Add(new OpeningEntity
        {
            Id = openingId,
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
            Posted = _clock.GetUtcNow(),
            Origin = Origin.Posted,
        });
        await db.SaveChangesAsync(Ct);
        return openingId;
    }

    private async Task<QueueState> StateOf(Guid openingId, string email)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.QueueEntries.AsNoTracking()
            .Where(q => q.OpeningId == openingId && db.Members.Any(m => m.Id == q.MemberId && m.Email == email))
            .Select(q => q.State).SingleAsync(Ct);
    }

    private async Task<JsonElement> OffersFor(string clerkId)
    {
        var res = await As(clerkId).GetAsync("/v1/me/offers", Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await Body(res)).GetProperty("offers");
    }

    private Task<HttpResponseMessage> Answer(string clerkId, Guid openingId, bool accept) =>
        As(clerkId).PostAsJsonAsync($"/v1/me/offers/{openingId}", new { accept }, Ct);

    private async Task<Guid> TwoInLineAsync()
    {
        var opening = await OpenOpeningAsync();
        await JoinAs("user_ada", "ada@example.test");
        await JoinAs("user_bob", "bob@example.test");
        Mailer.Clear();
        return opening;
    }

    [Fact]
    public async Task Listing_shows_only_my_offered_openings()
    {
        var opening = await TwoInLineAsync();

        var ada = await OffersFor("user_ada");
        var offer = Assert.Single(ada.EnumerateArray());
        Assert.Equal(opening, offer.GetProperty("openingId").GetGuid());
        Assert.Equal("Line cook cover", offer.GetProperty("title").GetString());
        Assert.Equal("Lumen Kitchens", offer.GetProperty("employer").GetString());
        Assert.Equal("Toronto", offer.GetProperty("location").GetString());
        Assert.Equal(2000, offer.GetProperty("pay").GetProperty("amount").GetInt64());
        Assert.True(offer.TryGetProperty("start", out _) && offer.TryGetProperty("end", out _) && offer.TryGetProperty("respondBy", out _));
        Assert.Equal(0, (await OffersFor("user_bob")).GetArrayLength());
    }

    [Fact]
    public async Task Accept_places_member()
    {
        var opening = await TwoInLineAsync();

        var res = await Answer("user_ada", opening, accept: true);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        var member = (await Body(await As("user_ada").GetAsync("/v1/me/member", Ct))).GetProperty("member");
        // Booked: the work starts later, so they count as placed only from that day.
        Assert.Equal("available", member.GetProperty("status").GetString());
        Assert.Equal("Line cook cover", Assert.Single(member.GetProperty("placements").EnumerateArray()).GetProperty("title").GetString());
        Assert.Equal(0, (await OffersFor("user_ada")).GetArrayLength());
    }

    [Fact]
    public async Task Declining_passes_the_offer_on_and_mails_the_next_person()
    {
        var opening = await TwoInLineAsync();

        var res = await Answer("user_ada", opening, accept: false);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(QueueState.Declined, await StateOf(opening, "ada@example.test"));
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
        Assert.Contains(Mailer.Sent, m => m.To.Contains("bob@example.test"));
    }

    [Fact]
    public async Task Accepting_after_deadline_is_409_and_line_moves()
    {
        var opening = await TwoInLineAsync();
        _clock.Advance(TimeSpan.FromHours(Queue48Plus));

        var res = await Answer("user_ada", opening, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.Equal("This offer has ended.", body.GetProperty("message").GetString());
        Assert.Equal(QueueState.Expired, await StateOf(opening, "ada@example.test"));
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
        Assert.Equal(1, (await OffersFor("user_bob")).GetArrayLength());
        // The next person is told before the 409 goes back.
        Assert.Contains(Mailer.Sent, m => m.To.Contains("bob@example.test"));
        var ada = (await Body(await As("user_ada").GetAsync("/v1/me/member", Ct))).GetProperty("member");
        Assert.Equal("available", ada.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Answering_after_the_worker_already_expired_it_is_409_ended()
    {
        var opening = await TwoInLineAsync();
        _clock.Advance(TimeSpan.FromHours(Queue48Plus));
        await using (var scope = _app.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<RotationEngine>().TickAsync(Ct);
        Assert.Equal(QueueState.Expired, await StateOf(opening, "ada@example.test"));

        var res = await Answer("user_ada", opening, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("This offer has ended.", (await Body(res)).GetProperty("message").GetString());
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
    }

    [Fact]
    public async Task Pausing_passes_offers_on()
    {
        var opening = await TwoInLineAsync();

        var paused = await As("user_ada").PostAsJsonAsync("/v1/me/member/status", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        Assert.Equal(0, (await OffersFor("user_ada")).GetArrayLength());
        Assert.Equal(1, (await OffersFor("user_bob")).GetArrayLength());
        Assert.Equal(QueueState.Offered, await StateOf(opening, "bob@example.test"));
        Assert.Contains(Mailer.Sent, m => m.To.Contains("bob@example.test"));
        // The paused member can no longer say yes to what they held.
        Assert.Equal(HttpStatusCode.Conflict, (await Answer("user_ada", opening, accept: true)).StatusCode);
    }

    [Fact]
    public async Task Answering_twice_is_409()
    {
        var opening = await TwoInLineAsync();
        Assert.Equal(HttpStatusCode.OK, (await Answer("user_ada", opening, accept: false)).StatusCode);

        var res = await Answer("user_ada", opening, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("You have already answered this offer.", (await Body(res)).GetProperty("message").GetString());
        Assert.Equal(QueueState.Declined, await StateOf(opening, "ada@example.test"));
    }

    [Fact]
    public async Task Cannot_answer_someone_elses_offer()
    {
        var opening = await TwoInLineAsync();

        // Bob is in line but holds no offer: 409, and nothing about Ada's offer or his own entry changes.
        var res = await Answer("user_bob", opening, accept: true);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("You have already answered this offer.", (await Body(res)).GetProperty("message").GetString());
        Assert.Equal(QueueState.Waiting, await StateOf(opening, "bob@example.test"));
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));
        Assert.Equal("available", (await Body(await As("user_bob").GetAsync("/v1/me/member", Ct))).GetProperty("member").GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_opening_I_am_not_in_line_for_is_404()
    {
        var opening = await TwoInLineAsync();
        await _factory.SeedAccountAsync("user_cara", Role.Member);

        Assert.Equal(HttpStatusCode.NotFound, (await Answer("user_cara", opening, accept: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Answer("user_cara", Guid.NewGuid(), accept: true)).StatusCode);
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));
    }

    [Fact]
    public async Task Missing_accept_is_422_and_changes_nothing()
    {
        var opening = await TwoInLineAsync();

        var res = await As("user_ada").PostAsJsonAsync($"/v1/me/offers/{opening}", new { }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(QueueState.Offered, await StateOf(opening, "ada@example.test"));
    }

    [Fact]
    public async Task Employers_and_signed_out_callers_cannot_use_offers()
    {
        await _factory.SeedAccountAsync("user_sam", Role.Employer);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_sam").GetAsync("/v1/me/offers", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Answer("user_sam", Guid.NewGuid(), accept: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateClient().GetAsync("/v1/me/offers", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateClient().PostAsJsonAsync($"/v1/me/offers/{Guid.NewGuid()}", new { accept = true }, Ct)).StatusCode);
    }

    // The widest offer window is 48 hours, so this is always past it.
    private const double Queue48Plus = 49;
}
