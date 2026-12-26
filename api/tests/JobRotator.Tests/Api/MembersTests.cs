using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class MembersTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static object Join(string email = "ada@example.test", string phone = "416-555-0100", object? skills = null, string plan = "standard") => new
    {
        name = "Ada Member",
        email,
        phone,
        location = "Toronto",
        anyLocation = false,
        headline = "Line cook",
        about = "Ready for cover shifts.",
        skills = skills ?? new[] { new { field = "Culinary", title = "Line cook", years = 5 } },
        kinds = new[] { "cover" },
        hours = "either",
        availableFrom = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
        groups = Array.Empty<string>(),
        referredBy = "",
        plan,
    };

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    /// <summary>Joins through the API and finishes joining: Clerk vouches for the email and a fresh phone, and the agreement is signed.</summary>
    private async Task<JsonElement> JoinAs(string clerkId, string email)
    {
        var phone = TestJoining.NextPhone();
        factory.Clerk.Vouch(clerkId, email, phone);
        var res = await As(clerkId).PostAsJsonAsync("/v1/members", Join(email, phone), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await As(clerkId).SignAgreementAsync("Ada Member", Ct);
    }

    /// <summary>An open Culinary opening in Toronto, a few days out, for members to line up behind.</summary>
    private async Task<Guid> OpenOpeningAsync(int spots = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var employerId = Guid.NewGuid();
        var openingId = Guid.NewGuid();
        db.Employers.Add(new EmployerEntity { Id = employerId, Name = "Lumen Kitchens", Contact = "Sam", Email = "sam@example.test", Location = Location.Toronto, Joined = DateTimeOffset.UtcNow });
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
            Spots = spots,
            Status = OpeningStatus.Open,
            Posted = DateTimeOffset.UtcNow,
            Origin = Origin.Posted,
        });
        await db.SaveChangesAsync(Ct);
        return openingId;
    }

    [Fact]
    public async Task Joining_creates_profile_and_sets_role()
    {
        factory.Clerk.Contacts["user_ada"] = new ClerkContact("ada@example.test", []);
        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(), Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        var member = body.GetProperty("member");
        Assert.Equal("Ada Member", member.GetProperty("name").GetString());
        Assert.Equal("ada@example.test", member.GetProperty("email").GetString());
        Assert.Equal("available", member.GetProperty("status").GetString());
        Assert.Equal(0, member.GetProperty("placements").GetArrayLength());
        Assert.Equal(("user_ada", Role.Member), Assert.Single(factory.Clerk.Roles));

        // Clerk had no name for them, so the users table takes the one they typed.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync(Ct);
            Assert.Equal(("user_ada", "Ada Member", "ada@example.test"), (user.ClerkUserId, user.Name, user.Email));
        }

        // The new account works straight away, with no stale role from before it existed.
        var again = await As("user_ada").GetAsync("/v1/me/member", Ct);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(member.GetProperty("id").GetString(), (await Body(again)).GetProperty("member").GetProperty("id").GetString());
    }

    [Fact]
    public async Task Joining_without_signing_in_is_401()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/members", Join(), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Joining_while_clerk_is_down_keeps_nothing_so_it_can_be_retried()
    {
        factory.Clerk.Down = true;
        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(), Ct);
        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());

        factory.Clerk.Down = false;
        var retry = await As("user_ada").PostAsJsonAsync("/v1/members", Join(), Ct);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    [Fact]
    public async Task Joining_twice_is_409()
    {
        await JoinAs("user_ada", "ada@example.test");

        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join("ada2@example.test"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Members.CountAsync(Ct));
    }

    [Fact]
    public async Task Employer_cannot_also_join_as_member()
    {
        await factory.SeedAccountAsync("user_emp", Role.Employer);

        var res = await As("user_emp").PostAsJsonAsync("/v1/members", Join(), Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Members.CountAsync(Ct));
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task Someone_elses_email_is_409()
    {
        await JoinAs("user_ada", "ada@example.test");
        // Clerk lets each address be verified once, but the table is the backstop: case does not make it new.
        factory.Clerk.Contacts["user_bob"] = new ClerkContact("ADA@example.test", []);

        var res = await As("user_bob").PostAsJsonAsync("/v1/members", Join("bob@example.test"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.DoesNotContain(factory.Clerk.Roles, r => r.ClerkId == "user_bob");
    }

    [Fact]
    public async Task Bad_phone_is_422_with_field_error()
    {
        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(phone: "call me"), Ct);

        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        var body = await Body(res);
        Assert.False(body.GetProperty("ok").GetBoolean());
        Assert.True(body.GetProperty("errors").TryGetProperty("phone", out var phone));
        Assert.DoesNotContain("\u2014", phone.GetString());
    }

    [Fact]
    public async Task Repeated_skill_fields_are_422_and_nothing_is_stored()
    {
        var skills = new[]
        {
            new { field = "Culinary", title = "Line cook", years = 5 },
            new { field = "Culinary", title = "Pastry", years = 1 },
        };

        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(skills: skills), Ct);

        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("errors").TryGetProperty("skills", out _));
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task Unknown_field_value_is_a_400_envelope()
    {
        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(plan: "platinum"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Joining_enters_matching_lines()
    {
        var openingId = await OpenOpeningAsync();

        await JoinAs("user_ada", "ada@example.test");
        var res = await As("user_ada").GetAsync("/v1/me/member", Ct);

        var lines = (await Body(res)).GetProperty("lines");
        var line = Assert.Single(lines.EnumerateArray());
        Assert.Equal(openingId.ToString(), line.GetProperty("openingId").GetString());
        Assert.Equal("Line cook cover", line.GetProperty("title").GetString());
        Assert.Equal("Lumen Kitchens", line.GetProperty("employer").GetString());
        Assert.Equal(1, line.GetProperty("place").GetInt32());
        Assert.Equal("offered", line.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Joining_with_an_offer_waiting_emails_the_offer_after_saving()
    {
        await OpenOpeningAsync();

        await JoinAs("user_ada", "ada@example.test");

        var mail = Assert.Single(factory.Mailer.Sent, m => m.To.Contains("ada@example.test"));
        Assert.Contains("Line cook cover", mail.Subject);
        Assert.DoesNotContain("\u2014", mail.Text);
    }

    [Fact]
    public async Task Changing_plan_never_changes_place()
    {
        await OpenOpeningAsync();
        await JoinAs("user_ada", "ada@example.test");
        await JoinAs("user_bob", "bob@example.test");
        var before = await Body(await As("user_bob").GetAsync("/v1/me/member", Ct));
        Assert.Equal(2, before.GetProperty("lines")[0].GetProperty("place").GetInt32());

        var res = await As("user_bob").PatchAsJsonAsync("/v1/me/member", new { plan = "senior" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("senior", (await Body(res)).GetProperty("member").GetProperty("plan").GetString());
        var after = await Body(await As("user_bob").GetAsync("/v1/me/member", Ct));
        Assert.Equal(2, after.GetProperty("lines")[0].GetProperty("place").GetInt32());
        var ada = await Body(await As("user_ada").GetAsync("/v1/me/member", Ct));
        Assert.Equal(1, ada.GetProperty("lines")[0].GetProperty("place").GetInt32());
    }

    [Theory]
    [InlineData(0, HttpStatusCode.Created)]
    [InlineData(-1, HttpStatusCode.UnprocessableEntity)]
    public async Task Someone_just_starting_can_join_with_no_years_of_experience(int years, HttpStatusCode expected)
    {
        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join(skills: new[] { new { field = "Culinary", title = "Line cook", years } }), Ct);

        Assert.Equal(expected, res.StatusCode);
        if (expected == HttpStatusCode.Created)
            Assert.Equal(0, (await Body(res)).GetProperty("member").GetProperty("skills")[0].GetProperty("years").GetInt32());
    }

    [Fact]
    public async Task Patch_changes_only_what_is_sent_and_replaces_skills()
    {
        await JoinAs("user_ada", "ada@example.test");

        var res = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new
        {
            headline = "Sous chef",
            skills = new[]
            {
                new { field = "Hospitality", title = "Server", years = 2 },
                new { field = "Culinary", title = "Line cook", years = 6 },
            },
        }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var member = (await Body(res)).GetProperty("member");
        Assert.Equal("Sous chef", member.GetProperty("headline").GetString());
        Assert.Equal("Ada Member", member.GetProperty("name").GetString());
        var skills = member.GetProperty("skills");
        Assert.Equal(2, skills.GetArrayLength());
        Assert.Equal("Hospitality", skills[0].GetProperty("field").GetString());
        Assert.Equal(6, skills[1].GetProperty("years").GetInt32());
    }

    [Fact]
    public async Task Patch_with_a_bad_value_is_422()
    {
        await JoinAs("user_ada", "ada@example.test");

        var res = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { name = "A" }, Ct);

        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("errors").TryGetProperty("name", out _));
    }

    [Fact]
    public async Task Patch_cannot_change_status()
    {
        await JoinAs("user_ada", "ada@example.test");

        var res = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { status = "hired", headline = "Cook" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("available", (await Body(res)).GetProperty("member").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pausing_passes_the_offer_on_at_once()
    {
        await OpenOpeningAsync();
        await JoinAs("user_ada", "ada@example.test");
        await JoinAs("user_bob", "bob@example.test");

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/status", new { status = "paused" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("paused", (await Body(res)).GetProperty("member").GetProperty("status").GetString());
        Assert.Equal(0, (await Body(await As("user_ada").GetAsync("/v1/me/member", Ct))).GetProperty("lines").GetArrayLength());
        var bob = (await Body(await As("user_bob").GetAsync("/v1/me/member", Ct))).GetProperty("lines")[0];
        Assert.Equal("offered", bob.GetProperty("state").GetString());
        Assert.Contains(factory.Mailer.Sent, m => m.To.Contains("bob@example.test"));
    }

    [Theory]
    [InlineData("placed")]
    [InlineData("hired")]
    [InlineData("busy")]
    public async Task Status_other_than_available_or_paused_is_rejected(string status)
    {
        await JoinAs("user_ada", "ada@example.test");

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/status", new { status }, Ct);

        Assert.True(res.StatusCode is HttpStatusCode.BadRequest or (HttpStatusCode)422);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task A_placed_member_can_say_they_are_available_again_and_rejoins_the_lines()
    {
        // A placement with no end date never frees itself, so the member says when it is over (as on the demo).
        await OpenOpeningAsync();
        await JoinAs("user_ada", "ada@example.test");
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Members.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MemberStatus.Placed), Ct);
        factory.Mailer.Clear();

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/status", new { status = "available" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var me = await Body(await As("user_ada").GetAsync("/v1/me/member", Ct));
        Assert.Equal("available", me.GetProperty("member").GetProperty("status").GetString());
        Assert.Equal(1, me.GetProperty("lines").GetArrayLength());
    }

    [Fact]
    public async Task A_hired_member_cannot_switch_status()
    {
        await OpenOpeningAsync();
        await JoinAs("user_ada", "ada@example.test");
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Members.ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MemberStatus.Hired), Ct);
        factory.Mailer.Clear();

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/status", new { status = "available" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.DoesNotContain("\u2014", (await Body(res)).GetProperty("message").GetString());
        await using var check = factory.Services.CreateAsyncScope();
        Assert.Equal(MemberStatus.Hired, await check.ServiceProvider.GetRequiredService<AppDbContext>().Members.Select(m => m.Status).SingleAsync(Ct));
        Assert.Empty(factory.Mailer.Sent);
    }

    [Fact]
    public async Task A_placement_with_no_opening_has_a_null_opening_id()
    {
        var joined = await JoinAs("user_ada", "ada@example.test");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Placements.Add(new PlacementEntity
            {
                Id = Guid.NewGuid(),
                MemberId = joined.GetProperty("id").GetGuid(),
                OpeningId = null,
                Title = "Prep cook",
                EmployerName = "Lumen Kitchens",
                Start = new DateOnly(2026, 1, 5),
                Hired = true,
            });
            await db.SaveChangesAsync(Ct);
        }

        var res = await As("user_ada").GetAsync("/v1/me/member", Ct);

        var text = await res.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("00000000-0000-0000-0000-000000000000", text);
        var placement = JsonDocument.Parse(text).RootElement.GetProperty("member").GetProperty("placements")[0];
        Assert.Equal(JsonValueKind.Null, placement.GetProperty("openingId").ValueKind);
    }
}
