using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace JobRotator.Tests.Api;

/// <summary>What the rotation and work tests share: a clock to move, people who join, a company, and the calls each of them makes.</summary>
public abstract class RotationScenario : IClassFixture<ApiFactory>, IAsyncLifetime
{
    protected readonly ApiFactory _factory;
    private readonly PostgresFixture _postgres;
    protected readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    protected readonly WebApplicationFactory<Program> _app;

    protected RotationScenario(ApiFactory factory, PostgresFixture postgres)
    {
        _factory = factory;
        _postgres = postgres;
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask InitializeAsync()
    {
        await _postgres.ResetAsync();
        Clerk.Clear();
        Mailer.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;
    protected MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();
    protected FakeClerkClient Clerk => _app.Services.GetRequiredService<FakeClerkClient>();
    protected DateOnly Today => BusinessClock.Today(_clock.GetUtcNow());
    protected HttpClient As(string clerkId) => _app.CreateClient().SignedInAs(clerkId);

    protected static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    protected async Task JoinAs(string clerkId, string title = "Line cook", string name = "Ada Member", string[]? groups = null)
    {
        var email = $"{clerkId}@example.test";
        var phone = TestJoining.NextPhone();
        Clerk.Vouch(clerkId, email, phone);
        var res = await As(clerkId).PostAsJsonAsync("/v1/members", new
        {
            name,
            email,
            phone,
            location = "Toronto",
            anyLocation = false,
            headline = title,
            about = "Ready to work.",
            skills = new[] { new { field = "Culinary", title, years = 2 } },
            kinds = new[] { "temporary" },
            hours = "either",
            availableFrom = Today.ToString("yyyy-MM-dd"),
            groups = groups ?? [],
            referredBy = "",
            plan = "standard",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        await As(clerkId).SignAgreementAsync(name, Ct);
        // Whoever joins first has waited longest: a minute apart keeps the order certain.
        _clock.Advance(TimeSpan.FromMinutes(1));
    }

    protected async Task RegisterEmployer(string clerkId = "user_sam")
    {
        Clerk.Contacts[clerkId] = new ClerkContact($"{clerkId}@lumen.test", []);
        var res = await As(clerkId).PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = $"{clerkId}@lumen.test", location = "Toronto" }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    protected object Role(int startsIn = 7, string? niche = "Line cook", bool openToAnyone = false, int groupSize = 5, string[]? credentials = null, string title = "Kitchen rotation") => new
    {
        title,
        field = "Culinary",
        kind = "temporary",
        coverReason = (string?)null,
        location = "Toronto",
        workplace = "On-site",
        hours = "full",
        start = Today.AddDays(startsIn).ToString("yyyy-MM-dd"),
        end = Today.AddDays(startsIn + 180).ToString("yyyy-MM-dd"),
        pay = new { amount = 2000, period = "hour" },
        summary = "Two-week stints in our kitchen.",
        requirements = Array.Empty<string>(),
        requiredCredentials = credentials ?? [],
        spots = 1,
        rotation = new { groupSize, stintWeeks = 2 },
        niche,
        openToAnyone,
    };

    /// <summary>A one-off role for one person: <paramref name="days"/> days from <paramref name="startsIn"/> days ahead.</summary>
    protected object OneOff(int startsIn, int days, string title, string? niche = "Line cook") => new
    {
        title,
        field = "Culinary",
        kind = "temporary",
        coverReason = (string?)null,
        location = "Toronto",
        workplace = "On-site",
        hours = "full",
        start = Today.AddDays(startsIn).ToString("yyyy-MM-dd"),
        end = Today.AddDays(startsIn + days - 1).ToString("yyyy-MM-dd"),
        pay = new { amount = 2000, period = "hour" },
        summary = "A few days in our kitchen.",
        requirements = Array.Empty<string>(),
        requiredCredentials = Array.Empty<string>(),
        spots = 1,
        rotation = (object?)null,
        niche,
        openToAnyone = false,
    };

    protected async Task<string> Status(string clerkId) =>
        (await Me(clerkId)).GetProperty("member").GetProperty("status").GetString()!;

    /// <summary>Posts a role as Sam's company. For a rotation role, Sam then accepts everyone in line unless <paramref name="accept"/> is false.</summary>
    protected async Task<Guid> PostRole(object role, bool accept = true)
    {
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", role, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var opening = (await Body(res)).GetProperty("opening");
        var id = opening.GetProperty("id").GetGuid();
        if (accept && opening.GetProperty("rotation").ValueKind != JsonValueKind.Null) await AcceptAll(id);
        return id;
    }

    protected async Task<List<JsonElement>> Line(Guid openingId) =>
        [.. (await Body(await As("user_sam").GetAsync($"/v1/me/openings/{openingId}/line", Ct))).GetProperty("line").EnumerateArray()];

    protected Task<HttpResponseMessage> Decide(Guid openingId, Guid memberId, bool accept, string? reason = null, string clerkId = "user_sam") =>
        As(clerkId).PostAsJsonAsync($"/v1/me/openings/{openingId}/candidates/{memberId}", new { accept, reason }, Ct);

    protected async Task AcceptAll(Guid openingId)
    {
        foreach (var person in await Line(openingId))
            Assert.Equal(HttpStatusCode.OK, (await Decide(openingId, person.GetProperty("memberId").GetGuid(), accept: true)).StatusCode);
    }

    protected async Task<Guid> MemberId(string clerkId) => (await Me(clerkId)).GetProperty("member").GetProperty("id").GetGuid();

    protected async Task<string?> Offered(Guid openingId)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (from q in db.QueueEntries.AsNoTracking()
                      where q.OpeningId == openingId && q.State == QueueState.Offered
                      join a in db.Accounts.AsNoTracking() on q.MemberId equals a.MemberId
                      select a.ClerkUserId).SingleOrDefaultAsync(Ct);
    }

    protected async Task<JsonElement> Me(string clerkId) => await Body(await As(clerkId).GetAsync("/v1/me/member", Ct));

    protected Task<HttpResponseMessage> Accept(string clerkId, Guid openingId) =>
        As(clerkId).PostAsJsonAsync($"/v1/me/offers/{openingId}", new { accept = true }, Ct);

    protected IEnumerable<string> Subjects => Mailer.Sent.Select(m => m.Subject);

    protected Task<HttpResponseMessage> Leave(string clerkId, Guid openingId, bool notStarted = false, string? reason = null) =>
        As(clerkId).PostAsJsonAsync($"/v1/me/member/work/{openingId}/leave", new { notStarted, reason }, Ct);

    protected async Task<List<JsonElement>> Work(string clerkId) => [.. (await Me(clerkId)).GetProperty("work").EnumerateArray()];
}
