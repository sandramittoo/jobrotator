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

/// <summary>Rotation roles through the API: groups, stints, applying, passing, ending early and niches.</summary>
[Collection(PostgresFixture.Collection)]
public class RotationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly WebApplicationFactory<Program> _app;

    public RotationTests(ApiFactory factory, PostgresFixture postgres)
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

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();
    private FakeClerkClient Clerk => _app.Services.GetRequiredService<FakeClerkClient>();
    private DateOnly Today => BusinessClock.Today(_clock.GetUtcNow());
    private HttpClient As(string clerkId) => _app.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private async Task JoinAs(string clerkId, string title = "Line cook", string name = "Ada Member", string[]? groups = null)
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

    private async Task RegisterEmployer(string clerkId = "user_sam")
    {
        Clerk.Contacts[clerkId] = new ClerkContact($"{clerkId}@lumen.test", []);
        var res = await As(clerkId).PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = $"{clerkId}@lumen.test", location = "Toronto" }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    private object Role(int startsIn = 7, string? niche = "Line cook", bool openToAnyone = false, int groupSize = 5, string[]? credentials = null, string title = "Kitchen rotation") => new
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
    private object OneOff(int startsIn, int days, string title, string? niche = "Line cook") => new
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

    private async Task<string> Status(string clerkId) =>
        (await Me(clerkId)).GetProperty("member").GetProperty("status").GetString()!;

    private async Task<Guid> PostRole(object role)
    {
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", role, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Body(res)).GetProperty("opening").GetProperty("id").GetGuid();
    }

    private async Task<string?> Offered(Guid openingId)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (from q in db.QueueEntries.AsNoTracking()
                      where q.OpeningId == openingId && q.State == QueueState.Offered
                      join a in db.Accounts.AsNoTracking() on q.MemberId equals a.MemberId
                      select a.ClerkUserId).SingleOrDefaultAsync(Ct);
    }

    private async Task<JsonElement> Me(string clerkId) => await Body(await As(clerkId).GetAsync("/v1/me/member", Ct));

    private Task<HttpResponseMessage> Accept(string clerkId, Guid openingId) =>
        As(clerkId).PostAsJsonAsync($"/v1/me/offers/{openingId}", new { accept = true }, Ct);

    private IEnumerable<string> Subjects => Mailer.Sent.Select(m => m.Subject);

    [Fact]
    public async Task Posting_a_rotation_role_offers_the_first_stint_and_tells_the_rest_of_the_group()
    {
        await RegisterEmployer();
        for (var i = 1; i <= 7; i++) await JoinAs($"user_{i}");
        await JoinAs("user_pastry", title: "Pastry chef");
        Mailer.Clear();

        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Role(), Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var opening = (await Body(res)).GetProperty("opening");
        Assert.Equal(5, opening.GetProperty("rotation").GetProperty("groupSize").GetInt32());
        Assert.Equal("Line cook", opening.GetProperty("niche").GetString());
        Assert.Equal("user_1", await Offered(opening.GetProperty("id").GetGuid()));
        // One offer for the first stint, and four "you are in rotation" emails: the group is five.
        Assert.Single(Subjects, s => s.StartsWith("You have an offer"));
        Assert.Equal(4, Subjects.Count(s => s.StartsWith("You are in rotation")));
        Assert.Contains("Your stint:", Mailer.Sent.Single(m => m.Subject.StartsWith("You have an offer")).Text);

        var third = (await Me("user_3")).GetProperty("lines")[0].GetProperty("turn");
        Assert.Equal(3, third.GetProperty("turn").GetInt32());
        Assert.Equal(5, third.GetProperty("of").GetInt32());
        // Sixth and seventh are in the line but not the group; the pastry chef is not a line cook.
        Assert.Equal(JsonValueKind.Null, (await Me("user_6")).GetProperty("lines")[0].GetProperty("turn").ValueKind);
        Assert.Equal(0, (await Me("user_pastry")).GetProperty("lines").GetArrayLength());
    }

    [Fact]
    public async Task Saying_yes_to_a_later_stint_leaves_someone_free_for_work_on_other_dates_until_it_starts()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        await JoinAs("user_2");
        var rotation = await PostRole(Role(startsIn: 7));

        // user_1 books days 7 to 20 and user_2 days 21 to 34. Neither has started, so both are still available.
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_1", rotation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_2", rotation)).StatusCode);
        Assert.Equal("available", await Status("user_1"));
        Assert.Equal("available", await Status("user_2"));

        // Days 1 to 3 clash with nobody: user_1 has waited longest since saying yes, so it is theirs to take.
        var early = await PostRole(OneOff(1, 3, "Weekend prep"));
        Assert.Equal("user_1", await Offered(early));
        // Days 10 to 12 fall inside user_1's stint, so they are left out and user_2 is offered it.
        var clash = await PostRole(OneOff(10, 3, "Holiday banquet"));
        Assert.Equal("user_2", await Offered(clash));

        // A yes to the early work keeps the stint, and they stay available until the day it starts.
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_1", early)).StatusCode);
        Assert.Equal(1, (await Me("user_1")).GetProperty("stints").GetArrayLength());
        Assert.Equal("available", await Status("user_1"));

        // The worker marks them placed on each start day and frees them the day after each end.
        _clock.Advance(TimeSpan.FromDays(1));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("placed", await Status("user_1"));
        _clock.Advance(TimeSpan.FromDays(3));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("available", await Status("user_1"));
        _clock.Advance(TimeSpan.FromDays(3));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("placed", await Status("user_1"));
        _clock.Advance(TimeSpan.FromDays(14));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("available", await Status("user_1"));
    }

    [Fact]
    public async Task A_placed_member_who_says_the_work_is_over_stays_available_and_their_placement_ends()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        var job = await PostRole(OneOff(1, 10, "Banquet season"));
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_1", job)).StatusCode);

        // Two days in, the worker has marked them placed.
        _clock.Advance(TimeSpan.FromDays(2));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("placed", await Status("user_1"));

        // They say it is over: free at once, and the worker does not mark them placed again.
        var res = await As("user_1").PostAsJsonAsync("/v1/me/member/status", new { status = "available" }, Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("available", await Status("user_1"));
        var placement = Assert.Single((await Me("user_1")).GetProperty("member").GetProperty("placements").EnumerateArray());
        Assert.Equal(Today.AddDays(-1).ToString("yyyy-MM-dd"), placement.GetProperty("end").GetString());
    }

    [Fact]
    public async Task Someone_who_leaves_a_rotation_group_for_other_work_is_told_and_keeps_a_place_in_line()
    {
        await RegisterEmployer();
        for (var i = 1; i <= 7; i++) await JoinAs($"user_{i}", title: i == 3 ? "Pastry chef" : "Line cook");
        // Open to anyone, so all seven are in line: a group of five, then user_6 and user_7.
        var rotation = await PostRole(Role(startsIn: 7, niche: null, openToAnyone: true, title: "Pantry rotation"));
        Mailer.Clear();

        // Only user_3 fits a pastry role, on days 1 to 3. Saying yes puts them at the back of the rotation's line.
        var pastry = await PostRole(OneOff(1, 3, "Pastry cover", niche: "Pastry"));
        Assert.Equal("user_3", await Offered(pastry));
        Mailer.Clear();
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_3", pastry)).StatusCode);

        var left = Assert.Single(Mailer.Sent, m => m.Subject == "Your place in the rotation has changed: Pantry rotation");
        Assert.Contains("user_3@example.test", left.To);
        Assert.Contains("You said yes to Pastry cover with Lumen Kitchens", left.Text);
        // user_6 moves into the group in their place.
        Assert.Single(Mailer.Sent, m => m.Subject == "You are in rotation: Pantry rotation" && m.To.Contains("user_6@example.test"));
        // user_3 is still in the rotation's line, and still available until the pastry work starts.
        Assert.Contains((await Me("user_3")).GetProperty("lines").EnumerateArray(), l => l.GetProperty("openingId").GetString() == rotation.ToString());
        Assert.Equal("available", await Status("user_3"));
    }

    [Fact]
    public async Task Bad_rotation_settings_and_unknown_niches_are_refused()
    {
        await RegisterEmployer();

        async Task<JsonElement> Errors(object role)
        {
            var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", role, Ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            return (await Body(res)).GetProperty("errors");
        }

        Assert.True((await Errors(Role(niche: "Underwater basket weaving"))).TryGetProperty("niche", out _));
        Assert.True((await Errors(Role(groupSize: 8))).TryGetProperty("rotation.groupSize", out _));
        Assert.True((await Errors(Role(openToAnyone: true))).TryGetProperty("niche", out _));
    }

    [Fact]
    public async Task A_stint_is_booked_reminded_worked_and_then_the_worker_goes_back_to_the_line()
    {
        await RegisterEmployer();
        for (var i = 1; i <= 3; i++) await JoinAs($"user_{i}");
        var role = await PostRole(Role(startsIn: 7));

        Assert.Equal(HttpStatusCode.OK, (await Accept("user_1", role)).StatusCode);
        var stint = (await Me("user_1")).GetProperty("stints")[0];
        Assert.Equal(Today.AddDays(7).ToString("yyyy-MM-dd"), stint.GetProperty("start").GetString());
        Assert.Equal(Today.AddDays(20).ToString("yyyy-MM-dd"), stint.GetProperty("end").GetString());
        // The next stint is offered straight away, to start the day after.
        Assert.Equal("user_2", await Offered(role));
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_2", role)).StatusCode);
        Assert.Null(await Offered(role));

        // A day before the stint: one "starts soon" email, however often the worker runs.
        Mailer.Clear();
        _clock.Advance(TimeSpan.FromDays(6));
        await Worker.RunOnceAsync(_app.Services, Ct);
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Single(Subjects, s => s.StartsWith("Your stint starts"));

        // The day after it ends, user_1 is free and back at the end of the line, and the third stint is offered.
        Mailer.Clear();
        _clock.Advance(TimeSpan.FromDays(15));
        await Worker.RunOnceAsync(_app.Services, Ct);

        var me = await Me("user_1");
        Assert.Equal("available", me.GetProperty("member").GetProperty("status").GetString());
        Assert.Equal(0, me.GetProperty("stints").GetArrayLength());
        Assert.Equal(role.ToString(), me.GetProperty("lines")[0].GetProperty("openingId").GetString());
        Assert.Single(Mailer.Sent, m => m.Subject.StartsWith("Your stint has ended") && m.To.Contains("user_1@example.test"));
        Assert.Equal("user_3", await Offered(role));
    }

    [Fact]
    public async Task Applying_puts_someone_outside_the_niche_in_line_and_withdrawing_takes_them_out()
    {
        await RegisterEmployer();
        await JoinAs("user_pastry", title: "Pastry");
        await JoinAs("user_cook");
        var role = await PostRole(Role(niche: "Pastry"));
        var needsCert = await PostRole(Role(niche: "Pastry", credentials: ["Food handler"]));

        var roles = (await Body(await As("user_cook").GetAsync("/v1/me/member/roles", Ct))).GetProperty("roles");
        var listed = Assert.Single(roles.EnumerateArray());
        Assert.Equal(role.ToString(), listed.GetProperty("opening").GetProperty("id").GetString());
        Assert.False(listed.GetProperty("applied").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await As("user_cook").PostAsync($"/v1/me/member/applications/{role}", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As("user_cook").PostAsync($"/v1/me/member/applications/{role}", null, Ct)).StatusCode);
        Assert.Equal(role.ToString(), (await Me("user_cook")).GetProperty("lines")[0].GetProperty("openingId").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_cook").PostAsync($"/v1/me/member/applications/{needsCert}", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_cook").PostAsync($"/v1/me/member/applications/{Guid.NewGuid()}", null, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await As("user_cook").DeleteAsync($"/v1/me/member/applications/{role}", Ct)).StatusCode);
        Assert.Equal(0, (await Me("user_cook")).GetProperty("lines").GetArrayLength());
    }

    [Fact]
    public async Task Passing_needs_a_reason_skips_the_next_person_and_admins_see_it()
    {
        await RegisterEmployer();
        await JoinAs("user_1", name: "Ana Fairchance", groups: ["fair-chance"]);
        await JoinAs("user_2");
        var role = await PostRole(Role());
        Assert.Equal("user_1", await Offered(role));

        var tooShort = await As("user_sam").PostAsJsonAsync($"/v1/me/openings/{role}/pass", new { reason = "no" }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooShort.StatusCode);
        await RegisterEmployer("user_other");
        var notTheirs = await As("user_other").PostAsJsonAsync($"/v1/me/openings/{role}/pass", new { reason = "Not the right fit for us." }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, notTheirs.StatusCode);

        var res = await As("user_sam").PostAsJsonAsync($"/v1/me/openings/{role}/pass", new { reason = "We need someone who can lift 50 lb." }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("user_2", await Offered(role));
        await _factory.SeedAccountAsync("admin_1", JobRotator.Api.Domain.Role.Admin);
        var passes = (await Body(await As("admin_1").GetAsync("/v1/admin/passes", Ct))).GetProperty("passes");
        var pass = Assert.Single(passes.EnumerateArray());
        Assert.Equal("Ana Fairchance", pass.GetProperty("memberName").GetString());
        Assert.Equal("fair-chance", pass.GetProperty("groups")[0].GetString());
        Assert.Equal("We need someone who can lift 50 lb.", pass.GetProperty("reason").GetString());
        // The member never sees the reason.
        Assert.DoesNotContain("lift", await (await As("user_1").GetAsync("/v1/me/member", Ct)).Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_sam").GetAsync("/v1/admin/passes", Ct)).StatusCode);
    }

    [Fact]
    public async Task Ending_a_stint_early_ends_it_today()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        await JoinAs("user_2");
        var role = await PostRole(Role(startsIn: 0));
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_sam").PostAsync($"/v1/me/openings/{role}/end-stint", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Accept("user_1", role)).StatusCode);

        var res = await As("user_sam").PostAsync($"/v1/me/openings/{role}/end-stint", null, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(Today.ToString("yyyy-MM-dd"), (await Me("user_1")).GetProperty("stints")[0].GetProperty("end").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_sam").PostAsync($"/v1/me/openings/{role}/end-stint", null, Ct)).StatusCode);

        _clock.Advance(TimeSpan.FromDays(1));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Equal("available", (await Me("user_1")).GetProperty("member").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Admins_add_niches_that_roles_can_then_use()
    {
        await _factory.SeedAccountAsync("admin_1", JobRotator.Api.Domain.Role.Admin);
        await RegisterEmployer();

        var res = await As("admin_1").PostAsJsonAsync("/v1/admin/niches", new { field = "Culinary", name = "Sushi" }, Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await As("admin_1").PostAsJsonAsync("/v1/admin/niches", new { field = "Culinary", name = "sushi" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await As("admin_1").PostAsJsonAsync("/v1/admin/niches", new { field = "Culinary", name = "Pastry" }, Ct)).StatusCode);
        var niches = (await Body(await _app.CreateClient().GetAsync("/v1/niches", Ct))).GetProperty("niches");
        var culinary = niches.EnumerateArray().Single(n => n.GetProperty("field").GetString() == "Culinary").GetProperty("niches");
        Assert.Equal("Sushi", culinary.EnumerateArray().Last().GetString());
        await PostRole(Role(niche: "Sushi"));
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_sam").PostAsJsonAsync("/v1/admin/niches", new { field = "Culinary", name = "Ramen" }, Ct)).StatusCode);
    }
}
