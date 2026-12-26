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
public class EmployersTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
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

    private static string DaysOut(int n) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(n).ToString("yyyy-MM-dd");

    private static Dictionary<string, object?> Opening(Action<Dictionary<string, object?>>? edit = null)
    {
        var o = new Dictionary<string, object?>
        {
            ["title"] = "Line cook cover",
            ["field"] = "Culinary",
            ["kind"] = "cover",
            ["coverReason"] = "Sick day",
            ["location"] = "Toronto",
            ["workplace"] = "On-site",
            ["hours"] = "full",
            ["start"] = DaysOut(10),
            ["end"] = DaysOut(11),
            ["pay"] = new { amount = 2000, period = "hour" },
            ["summary"] = "Cover a sick day on the line.",
            ["requirements"] = new[] { "Food handler certificate" },
            ["requiredCredentials"] = Array.Empty<string>(),
            ["spots"] = 1,
        };
        edit?.Invoke(o);
        return o;
    }

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private async Task<Guid> PostAsync(string clerkId, Dictionary<string, object?>? opening = null)
    {
        var res = await As(clerkId).PostAsJsonAsync("/v1/me/openings", opening ?? Opening(), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Body(res)).GetProperty("opening").GetProperty("id").GetGuid();
    }

    /// <summary>An available member who matches the default opening, with every private field filled in.</summary>
    private async Task<Guid> SeedMemberAsync(string name = "Ana Maria Lopez")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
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
            Email = "ana@x.com",
            Phone = "416 555 0100",
            Location = Location.Toronto,
            Headline = "Cook",
            Kinds = [WorkKind.Cover],
            Hours = Hours.Either,
            AvailableFrom = DateOnly.FromDateTime(DateTime.UtcNow),
            Groups = [Group.FairChance],
            ReferredBy = "Ms Lee",
            Plan = MembershipId.Student,
            Status = MemberStatus.Available,
            Joined = DateTimeOffset.UtcNow.AddDays(-5),
            Skills = [new MemberSkillEntity { MemberId = id, Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 4 }],
            Credentials = [new CredentialEntity { Id = Guid.NewGuid(), MemberId = id, Kind = CredentialKind.Certificate, Name = "Food handler", Issuer = "City", Year = "2025", ProofKey = "proof/ana.pdf", ProofName = "ana-proof.pdf", ProofType = "application/pdf", ProofSize = 10, UploadedAt = DateTimeOffset.UtcNow }],
        });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    [Fact]
    public async Task Registering_creates_profile_and_sets_role()
    {
        factory.Clerk.Contacts["user_sam"] = new ClerkContact("sam@lumen.test", []);
        var res = await As("user_sam").PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" }, Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var employer = (await Body(res)).GetProperty("employer");
        Assert.Equal("Lumen Kitchens", employer.GetProperty("name").GetString());
        Assert.Equal("sam@lumen.test", employer.GetProperty("email").GetString());
        Assert.Equal(("user_sam", Role.Employer), Assert.Single(factory.Clerk.Roles));
        // The person's own name, not the company's.
        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.Equal("Sam", (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync(Ct)).Name);

        var again = await As("user_sam").GetAsync("/v1/me/employer", Ct);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(employer.GetProperty("id").GetString(), (await Body(again)).GetProperty("employer").GetProperty("id").GetString());
    }

    [Fact]
    public async Task Registering_while_clerk_is_down_keeps_nothing_so_it_can_be_retried()
    {
        factory.Clerk.Down = true;
        var form = new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" };
        var res = await As("user_sam").PostAsJsonAsync("/v1/employers", form, Ct);
        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);

        factory.Clerk.Down = false;
        Assert.Equal(HttpStatusCode.Created, (await As("user_sam").PostAsJsonAsync("/v1/employers", form, Ct)).StatusCode);
    }

    [Fact]
    public async Task Registering_twice_is_409_and_keeps_one_profile()
    {
        var form = new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" };
        await As("user_sam").PostAsJsonAsync("/v1/employers", form, Ct);

        var res = await As("user_sam").PostAsJsonAsync("/v1/employers", form with { email = "other@lumen.test" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Employers.CountAsync(Ct));
    }

    [Fact]
    public async Task Member_cannot_register_as_employer()
    {
        await factory.SeedAccountAsync("user_ada", Role.Member);

        var res = await As("user_ada").PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Employers.CountAsync(Ct));
    }

    [Fact]
    public async Task Duplicate_email_is_409()
    {
        await factory.SeedAccountAsync("user_first", Role.Employer);
        factory.Clerk.Contacts["user_sam"] = new ClerkContact("USER_FIRST@example.test", []);
        var res = await As("user_sam").PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Registering_uses_the_email_clerk_verified_not_the_one_sent()
    {
        factory.Clerk.Contacts["user_sam"] = new ClerkContact("sam@lumen.test", []);
        var res = await As("user_sam").PostAsJsonAsync("/v1/employers",
            new { name = "Fake Corp", contact = "Sam", email = "hr@real-company.test", location = "Toronto" }, Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal("sam@lumen.test", (await Body(res)).GetProperty("employer").GetProperty("email").GetString());
    }

    [Fact]
    public async Task Registering_without_a_verified_email_is_400()
    {
        factory.Clerk.Contacts["user_sam"] = new ClerkContact(null, []);
        var res = await As("user_sam").PostAsJsonAsync("/v1/employers",
            new { name = "Lumen Kitchens", contact = "Sam", email = "sam@lumen.test", location = "Toronto" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task Employer_can_update_their_profile()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PatchAsJsonAsync("/v1/me/employer", new { contact = "Sam Okoye" }, Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("Sam Okoye", (await Body(res)).GetProperty("employer").GetProperty("contact").GetString());
    }

    [Fact]
    public async Task Members_cannot_use_employer_routes()
    {
        await factory.SeedAccountAsync("user_ada", Role.Member);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_ada").GetAsync("/v1/me/openings", Ct)).StatusCode);
    }

    [Fact]
    public async Task Posting_goes_live_and_offers()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var memberId = await SeedMemberAsync();

        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(), Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await Body(res);
        var opening = body.GetProperty("opening");
        Assert.Equal("open", opening.GetProperty("status").GetString());
        Assert.Equal("posted", opening.GetProperty("origin").GetString());
        Assert.False(opening.TryGetProperty("queue", out _));
        Assert.Equal(1, body.GetProperty("counts").GetProperty("offered").GetInt32());

        var mail = Assert.Single(factory.Mailer.Sent);
        Assert.Contains("ana@x.com", mail.To);

        var list = await Body(await As("user_sam").GetAsync("/v1/me/openings", Ct));
        var item = Assert.Single(list.GetProperty("openings").EnumerateArray());
        Assert.Equal(opening.GetProperty("id").GetGuid(), item.GetProperty("opening").GetProperty("id").GetGuid());
        Assert.Equal(1, item.GetProperty("counts").GetProperty("offered").GetInt32());
        Assert.NotEqual(Guid.Empty, memberId);
    }

    [Fact]
    public async Task Line_view_never_leaks_private_fields()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        await SeedMemberAsync();
        var id = await PostAsync("user_sam");

        var res = await As("user_sam").GetAsync($"/v1/me/openings/{id}/line", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync(Ct);
        // The first name shows once the work has been offered to them. Nothing else about them does.
        foreach (var s in new[] { "ana@x.com", "416 555 0100", "fair-chance", "Ms Lee", "proof", "student", "referredBy", "plan", "Lopez", "Maria" })
            Assert.DoesNotContain(s, text);
        var line = Assert.Single(JsonDocument.Parse(text).RootElement.GetProperty("line").EnumerateArray());
        Assert.Equal("Ana", line.GetProperty("firstName").GetString());
        Assert.Equal(JsonValueKind.Null, line.GetProperty("resume").ValueKind);
        Assert.Equal("Line cook", Assert.Single(line.GetProperty("skills").EnumerateArray()).GetProperty("title").GetString());
        Assert.Equal("offered", line.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Activity_has_the_offer_deadline_and_events_without_private_fields()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var memberId = await SeedMemberAsync();
        var id = await PostAsync("user_sam");

        var res = await As("user_sam").GetAsync("/v1/me/activity", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync(Ct);
        foreach (var s in new[] { "ana@x.com", "416 555 0100", "Lopez", "Maria" })
            Assert.DoesNotContain(s, text);
        var body = JsonDocument.Parse(text).RootElement;
        var next = body.GetProperty("next");
        Assert.Equal("Ana", next.GetProperty("firstName").GetString());
        Assert.Equal(id, next.GetProperty("openingId").GetGuid());
        Assert.Equal(1, next.GetProperty("candidate").GetInt32());
        Assert.Equal(1, next.GetProperty("inLine").GetInt32());
        Assert.NotEqual(default, next.GetProperty("respondBy").GetDateTimeOffset());
        var kinds = body.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
        Assert.Contains("posted", kinds);
        Assert.Contains("offered", kinds);

        // Say yes and fill the opening: the yes shows the first name, the opening shows as filled, nothing is due.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entry = await db.QueueEntries.SingleAsync(q => q.OpeningId == id && q.MemberId == memberId, Ct);
            entry.State = QueueState.Accepted;
            entry.RespondedAt = DateTimeOffset.UtcNow;
            (await db.Openings.SingleAsync(o => o.Id == id, Ct)).Status = OpeningStatus.Filled;
            await db.SaveChangesAsync(Ct);
        }
        var after = (await Body(await As("user_sam").GetAsync("/v1/me/activity", Ct)));
        Assert.Equal(JsonValueKind.Null, after.GetProperty("next").ValueKind);
        var events = after.GetProperty("events").EnumerateArray().ToList();
        var yes = Assert.Single(events, e => e.GetProperty("kind").GetString() == "accepted");
        Assert.Equal("Ana", yes.GetProperty("firstName").GetString());
        Assert.Contains(events, e => e.GetProperty("kind").GetString() == "filled");
        Assert.DoesNotContain("Lopez", after.GetRawText());

        // Another employer sees none of it.
        await factory.SeedAccountAsync("user_eve", Role.Employer);
        Assert.Empty((await Body(await As("user_eve").GetAsync("/v1/me/activity", Ct))).GetProperty("events").EnumerateArray());
    }

    [Fact]
    public async Task Other_employers_line_is_404()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        await factory.SeedAccountAsync("user_eve", Role.Employer);
        var id = await PostAsync("user_sam");

        Assert.Equal(HttpStatusCode.NotFound, (await As("user_eve").GetAsync($"/v1/me/openings/{id}/line", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await As("user_eve").PatchAsJsonAsync($"/v1/me/openings/{id}/status", new { status = "closed" }, Ct)).StatusCode);
        Assert.Empty((await Body(await As("user_eve").GetAsync("/v1/me/openings", Ct))).GetProperty("openings").EnumerateArray());
    }

    [Fact]
    public async Task Pausing_takes_the_offer_back_and_reopening_offers_again()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        await SeedMemberAsync();
        var id = await PostAsync("user_sam");

        var paused = await As("user_sam").PatchAsJsonAsync($"/v1/me/openings/{id}/status", new { status = "paused" }, Ct);
        Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
        var body = await Body(paused);
        Assert.Equal("paused", body.GetProperty("opening").GetProperty("status").GetString());
        Assert.Equal(0, body.GetProperty("counts").GetProperty("offered").GetInt32());

        factory.Mailer.Clear();
        var reopened = await Body(await As("user_sam").PatchAsJsonAsync($"/v1/me/openings/{id}/status", new { status = "open" }, Ct));
        Assert.Equal(1, reopened.GetProperty("counts").GetProperty("offered").GetInt32());
        Assert.Single(factory.Mailer.Sent);
    }

    [Fact]
    public async Task Status_filled_is_not_settable_by_an_employer()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var id = await PostAsync("user_sam");
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await As("user_sam").PatchAsJsonAsync($"/v1/me/openings/{id}/status", new { status = "filled" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Placed_lists_first_names_for_own_openings_only()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        await factory.SeedAccountAsync("user_eve", Role.Employer);
        var memberId = await SeedMemberAsync();
        var mine = await PostAsync("user_sam");
        var theirs = await PostAsync("user_eve");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var start = DateOnly.FromDateTime(DateTime.UtcNow);
            db.Placements.Add(new PlacementEntity { Id = Guid.NewGuid(), MemberId = memberId, OpeningId = mine, Title = "Line cook cover", EmployerName = "sam", Start = start });
            db.Placements.Add(new PlacementEntity { Id = Guid.NewGuid(), MemberId = memberId, OpeningId = theirs, Title = "Other job", EmployerName = "eve", Start = start });
            await db.SaveChangesAsync(Ct);
        }

        var res = await As("user_sam").GetAsync("/v1/me/placed", Ct);

        var text = await res.Content.ReadAsStringAsync(Ct);
        var placed = Assert.Single(JsonDocument.Parse(text).RootElement.GetProperty("placed").EnumerateArray());
        Assert.Equal("Ana", placed.GetProperty("firstName").GetString());
        Assert.Equal("Line cook cover", placed.GetProperty("title").GetString());
        Assert.DoesNotContain("Lopez", text);
        Assert.DoesNotContain("ana@x.com", text);
    }

    [Fact]
    public async Task Cover_without_reason_is_422()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(o => o["coverReason"] = null), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("errors").TryGetProperty("coverReason", out _));
    }

    [Fact]
    public async Task Reason_on_non_cover_work_is_422()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(o => o["kind"] = "temporary"), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    public static TheoryData<string, object?> BadFields => new()
    {
        { "title", "x" },
        { "spots", 0 },
        { "spots", 51 },
        { "pay", new { amount = 0, period = "hour" } },
        { "requiredCredentials", Enumerable.Range(0, 11).Select(i => $"c{i}").ToArray() },
    };

    [Theory]
    [MemberData(nameof(BadFields))]
    public async Task Invalid_opening_fields_are_422(string field, object? value)
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(o => o[field] = value), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    private async Task<JsonElement> Rejected(Action<Dictionary<string, object?>> edit)
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(edit), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        return (await Body(res)).GetProperty("errors");
    }

    [Fact]
    public async Task Cover_without_reason_uses_the_demo_message()
    {
        var errors = await Rejected(o => o["coverReason"] = null);
        Assert.Equal("Choose why cover is needed.", errors.GetProperty("coverReason").GetString());
    }

    [Theory]
    [InlineData("temporary")]
    [InlineData("contract")]
    [InlineData("cover")]
    public async Task Non_permanent_work_needs_an_end_date(string kind)
    {
        var errors = await Rejected(o => { o["kind"] = kind; o["end"] = null; o["coverReason"] = kind == "cover" ? "Sick day" : null; });
        Assert.Equal("Add an end date.", errors.GetProperty("end").GetString());
    }

    [Fact]
    public async Task Permanent_work_may_have_no_end_date()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings",
            Opening(o => { o["kind"] = "permanent"; o["end"] = null; o["coverReason"] = null; }), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    [Fact]
    public async Task End_before_start_uses_the_demo_message()
    {
        var errors = await Rejected(o => o["end"] = DaysOut(5));
        Assert.Equal("The end date is before the start.", errors.GetProperty("end").GetString());
    }

    [Fact]
    public async Task Demo_field_messages_are_kept()
    {
        var errors = await Rejected(o => { o["title"] = ""; o["summary"] = ""; o["spots"] = 0; o["pay"] = new { amount = 0, period = "hour" }; });
        Assert.Equal("Add a job title.", errors.GetProperty("title").GetString());
        Assert.Equal("Describe the work in a sentence or two.", errors.GetProperty("summary").GetString());
        Assert.Equal("At least one person.", errors.GetProperty("spots").GetString());
        Assert.Equal("Pay must be above zero.", errors.GetProperty("pay.amount").GetString());
    }

    [Fact]
    public async Task End_before_start_is_422()
    {
        await factory.SeedAccountAsync("user_sam", Role.Employer);
        var res = await As("user_sam").PostAsJsonAsync("/v1/me/openings", Opening(o => o["end"] = DaysOut(5)), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("errors").TryGetProperty("end", out _));
    }
}
