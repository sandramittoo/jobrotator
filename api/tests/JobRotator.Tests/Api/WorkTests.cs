using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

/// <summary>What happens after a yes, and the ways a line or a role can end: every side is told, and nobody is left stuck.</summary>
[Collection(PostgresFixture.Collection)]
public class WorkTests(ApiFactory factory, PostgresFixture postgres) : RotationScenario(factory, postgres)
{
    private HttpClient Sam => As("user_sam");

    private string TextOf(string subject) => Assert.Single(Mailer.Sent, m => m.Subject == subject).Text;

    private async Task<T> Read<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task Write(Func<AppDbContext, Task> change)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
    }

    private Task Tick() => Worker.RunOnceAsync(_app.Services, Ct);

    private async Task<string> StatusOf(Guid opening) => (await Read(db => db.Openings.AsNoTracking().Where(o => o.Id == opening).Select(o => o.Status).SingleAsync(Ct))).ToString();

    private async Task Pass(string clerkId, Guid opening) =>
        Assert.Equal(HttpStatusCode.OK, (await As(clerkId).PostAsJsonAsync($"/v1/me/offers/{opening}", new { accept = false }, Ct)).StatusCode);

    [Fact]
    public async Task A_yes_gives_each_side_the_other_s_contact_details_and_not_before()
    {
        await RegisterEmployer();
        await JoinAs("user_1", name: "Ana Okafor");
        var role = await PostRole(OneOff(3, 5, "Prep cover"));
        Assert.Equal(JsonValueKind.Null, (await Line(role)).Single().GetProperty("contact").ValueKind);
        Mailer.Clear();

        await Accept("user_1", role);

        var contact = (await Line(role)).Single().GetProperty("contact");
        Assert.Equal(("Ana Okafor", "user_1@example.test"), (contact.GetProperty("name").GetString(), contact.GetProperty("email").GetString()));
        Assert.StartsWith("647-", contact.GetProperty("phone").GetString());
        var work = (await Work("user_1")).Single();
        Assert.Equal(("Sam", "user_sam@lumen.test", "Toronto"), (work.GetProperty("contact").GetString(), work.GetProperty("contactEmail").GetString(), work.GetProperty("location").GetString()));

        Assert.Contains("Your contact there is Sam: user_sam@lumen.test.", TextOf("You are booked: Prep cover"));
        var toCompany = TextOf("Ana said yes: Prep cover");
        Assert.Contains("That fills the role.", toCompany);
        Assert.Contains("Email: user_1@example.test", toCompany);
    }

    [Fact]
    public async Task A_company_hears_when_its_line_runs_out_and_can_offer_it_again_to_whoever_missed_it()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        await JoinAs("user_2");
        var role = await PostRole(OneOff(10, 5, "Prep cover"));
        Assert.Equal(HttpStatusCode.Conflict, (await Sam.PostAsync($"/v1/me/openings/{role}/offer-again", null, Ct)).StatusCode);
        await Pass("user_1", role);
        Assert.DoesNotContain(Subjects, s => s.StartsWith("Nobody is left"));
        _clock.Advance(TimeSpan.FromDays(3));
        await Tick();

        Assert.Contains("One person missed the offer", TextOf("Nobody is left in line: Prep cover"));
        await Tick();
        Assert.Single(Subjects, s => s.StartsWith("Nobody is left"));

        Assert.Equal(HttpStatusCode.OK, (await Sam.PostAsync($"/v1/me/openings/{role}/offer-again", null, Ct)).StatusCode);
        // Back to the one who missed it, never to the one who said no.
        Assert.Equal("user_2", await Offered(role));
        await RegisterEmployer("user_rival");
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_rival").PostAsync($"/v1/me/openings/{role}/offer-again", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Closing_a_role_keeps_booked_work_unless_the_company_ends_it_and_then_people_are_told()
    {
        await RegisterEmployer();
        await JoinAs("user_1", name: "Ana One");
        await JoinAs("user_2", name: "Ben Two");
        var role = await PostRole(Role(startsIn: 0));
        await Accept("user_1", role);
        await Accept("user_2", role);
        _clock.Advance(TimeSpan.FromDays(2));
        Mailer.Clear();
        Task<HttpResponseMessage> Set(string status, bool endWork) => Sam.PatchAsJsonAsync($"/v1/me/openings/{role}/status", new { status, endWork }, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Set("paused", true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Set("closed", false)).StatusCode);
        Assert.Equal((1, 1, 0), ((await Work("user_1")).Count, (await Work("user_2")).Count, Mailer.Sent.Count));

        Assert.Equal(HttpStatusCode.OK, (await Set("closed", true)).StatusCode);
        Assert.Contains($"Your last day is {JobRotator.Api.Services.MailTemplates.Day(Today)}.", TextOf("Your work is ending early: Kitchen rotation"));
        Assert.Contains("please do not go in", TextOf("Cancelled: Kitchen rotation"));
        Assert.Equal(Today.ToString("yyyy-MM-dd"), (await Work("user_1")).Single().GetProperty("end").GetString());
        Assert.Empty(await Work("user_2"));
        Assert.Equal("Closed", await StatusOf(role));
    }

    [Fact]
    public async Task A_company_reports_a_no_show_on_a_filled_role_and_the_next_person_is_offered_it()
    {
        await RegisterEmployer();
        await RegisterEmployer("user_rival");
        await JoinAs("user_1");
        await JoinAs("user_2");
        var role = await PostRole(OneOff(0, 5, "Prep cover"));
        await Accept("user_1", role);
        var ana = await MemberId("user_1");
        Assert.Equal("Filled", await StatusOf(role));
        _clock.Advance(TimeSpan.FromDays(1));
        Task<HttpResponseMessage> End(string who, bool notStarted) => As(who).PostAsJsonAsync($"/v1/me/openings/{role}/people/{ana}/end", new { notStarted }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, (await End("user_rival", true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await End("user_sam", true)).StatusCode);

        Assert.Equal(("Open", "user_2", "available"), (await StatusOf(role), await Offered(role), await Status("user_1")));
        Assert.Empty(await Work("user_1"));
        Assert.Contains("Cancelled: Prep cover", Subjects);
        Assert.Equal(HttpStatusCode.NotFound, (await End("user_sam", true)).StatusCode);
    }

    [Fact]
    public async Task Work_a_company_ends_early_does_not_read_as_a_no()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        await JoinAs("user_2");
        var role = await PostRole(OneOff(0, 5, "Prep cover"));
        await Accept("user_1", role);
        var person = (await Line(role))[0].GetProperty("memberId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Sam.PostAsJsonAsync($"/v1/me/openings/{role}/people/{person}/end", new { notStarted = false }, Ct)).StatusCode);

        var events = (await Sam.GetFromJsonAsync<JsonElement>("/v1/me/activity", Ct)).GetProperty("events").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
        Assert.Contains("ended", events);
        Assert.DoesNotContain("declined", events);
    }

    [Fact]
    public async Task A_member_leaves_a_line_for_good_and_can_come_back_by_applying()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        await JoinAs("user_2");
        var role = await PostRole(Role(startsIn: 0));
        await Accept("user_1", role);
        // user_2 holds the offer for the next stint: answering it is how they say no to that.
        Assert.Equal(HttpStatusCode.Conflict, (await As("user_2").PostAsync($"/v1/me/member/lines/{role}/leave", null, Ct)).StatusCode);
        await JoinAs("user_3");
        await AcceptAll(role);

        Assert.Equal(HttpStatusCode.OK, (await As("user_3").PostAsync($"/v1/me/member/lines/{role}/leave", null, Ct)).StatusCode);
        Assert.Equal(0, (await Me("user_3")).GetProperty("lines").GetArrayLength());

        // A new round starts when the stint ends: still out.
        _clock.Advance(TimeSpan.FromDays(15));
        await Tick();
        Assert.Equal(0, (await Me("user_3")).GetProperty("lines").GetArrayLength());

        var roles = (await Body(await As("user_3").GetAsync("/v1/me/member/roles", Ct))).GetProperty("roles").EnumerateArray();
        Assert.Equal(role, Assert.Single(roles).GetProperty("opening").GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await As("user_3").PostAsync($"/v1/me/member/applications/{role}", null, Ct)).StatusCode);
        Assert.Equal(1, (await Me("user_3")).GetProperty("lines").GetArrayLength());
    }

    private object Edit(int startsIn, int days, long amount = 2000, string title = "Prep cover", string summary = "Mornings only.") => new
    {
        title, summary, requirements = new[] { "Own knives" }, pay = new { amount, period = "hour" },
        start = Today.AddDays(startsIn).ToString("yyyy-MM-dd"), end = Today.AddDays(startsIn + days - 1).ToString("yyyy-MM-dd"),
    };

    private async Task<(HttpStatusCode Status, JsonElement Body)> Patch(Guid role, object edit, string who = "user_sam")
    {
        var res = await As(who).PatchAsJsonAsync($"/v1/me/openings/{role}", edit, Ct);
        return (res.StatusCode, await Body(res));
    }

    [Fact]
    public async Task A_company_corrects_an_opening_without_losing_its_line()
    {
        await RegisterEmployer();
        await RegisterEmployer("user_rival");
        await JoinAs("user_1");
        var role = await PostRole(OneOff(3, 5, "Prep covr"));

        Assert.Equal(HttpStatusCode.NotFound, (await Patch(role, Edit(4, 6), "user_rival")).Status);
        Assert.True((await Patch(role, Edit(4, 0))).Body.GetProperty("errors").TryGetProperty("end", out _));
        var (status, body) = await Patch(role, Edit(4, 6, amount: 2500));

        Assert.Equal(HttpStatusCode.OK, status);
        var opening = body.GetProperty("opening");
        Assert.Equal(("Prep cover", "Mornings only.", 2500L, Today.AddDays(9).ToString("yyyy-MM-dd")),
            (opening.GetProperty("title").GetString(), opening.GetProperty("summary").GetString(), opening.GetProperty("pay").GetProperty("amount").GetInt64(), opening.GetProperty("end").GetString()));
        Assert.Equal("user_1", await Offered(role));
    }

    [Fact]
    public async Task What_booked_people_were_promised_cannot_be_edited_away()
    {
        await RegisterEmployer();
        await JoinAs("user_1", name: "Ana One");
        var role = await PostRole(Role(startsIn: 0));
        await Accept("user_1", role);
        Mailer.Clear();

        var errors = (await Patch(role, new
        {
            title = "Kitchen rotation", summary = "x", requirements = Array.Empty<string>(), pay = new { amount = 1500, period = "hour" },
            start = Today.AddDays(1).ToString("yyyy-MM-dd"), end = Today.AddDays(200).ToString("yyyy-MM-dd"),
        })).Body.GetProperty("errors");
        Assert.True(errors.TryGetProperty("start", out _) && errors.TryGetProperty("pay.amount", out _) && !errors.TryGetProperty("end", out _));

        // Longer and better paid is fine, and whoever is booked hears about the pay.
        Assert.Equal(HttpStatusCode.OK, (await Patch(role, Edit(0, 250, amount: 2200, title: "Kitchen rotation"))).Status);
        Assert.Contains("$22 per hour", TextOf("Your pay has gone up: Kitchen rotation"));

        await JoinAs("user_2", name: "Ben Two");
        var cover = await PostRole(new
        {
            title = "Two people", field = "Culinary", kind = "temporary", location = "Toronto", workplace = "On-site", hours = "full",
            start = Today.AddDays(30).ToString("yyyy-MM-dd"), end = Today.AddDays(34).ToString("yyyy-MM-dd"), pay = new { amount = 2000, period = "hour" }, summary = "Two.",
            requirements = Array.Empty<string>(), requiredCredentials = Array.Empty<string>(), spots = 2, niche = "Line cook",
        });
        await Accept("user_2", cover);
        Assert.Contains("Ben has said yes to these dates", (await Patch(cover, Edit(30, 3))).Body.GetProperty("errors").GetProperty("end").GetString());
    }

    [Fact]
    public async Task A_role_whose_end_date_has_passed_is_closed_and_the_company_is_told()
    {
        await RegisterEmployer();
        await JoinAs("user_1");
        var open = await PostRole(OneOff(0, 3, "Short cover"));
        var paused = await PostRole(OneOff(0, 3, "Paused cover"));
        await Sam.PatchAsJsonAsync($"/v1/me/openings/{paused}/status", new { status = "paused" }, Ct);
        _clock.Advance(TimeSpan.FromDays(2));
        await Tick();
        Assert.Equal("Open", await StatusOf(open));

        _clock.Advance(TimeSpan.FromDays(1));
        await Tick();
        await Tick();

        Assert.Equal(("Closed", "Closed"), (await StatusOf(open), await StatusOf(paused)));
        Assert.Equal(2, Subjects.Count(s => s.EndsWith("has finished")));
        Assert.Equal(HttpStatusCode.Conflict, (await Accept("user_1", open)).StatusCode);
    }

    [Fact]
    public async Task Hiring_someone_for_good_is_answered_reminded_withdrawn_and_called_off()
    {
        await RegisterEmployer();
        await RegisterEmployer("user_rival");
        await JoinAs("user_1", name: "Ana One");
        var ana = await MemberId("user_1");
        // Booked with someone else for next month as well.
        var later = (await Body(await As("user_rival").PostAsJsonAsync("/v1/me/openings", OneOff(30, 5, "Rival cover"), Ct))).GetProperty("opening").GetProperty("id").GetGuid();
        await Accept("user_1", later);
        var role = await PostRole(OneOff(0, 5, "Prep cover"));
        await Accept("user_1", role);
        async Task<Guid> Offer() => (await Body(await Sam.PostAsJsonAsync("/v1/me/buyouts", new { memberId = ana, openingId = role, role = "Prep cook", amount = 150_000 }, Ct)))
            .GetProperty("buyout").GetProperty("id").GetGuid();

        var first = await Offer();
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_rival").DeleteAsync($"/v1/me/buyouts/{first}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Sam.DeleteAsync($"/v1/me/buyouts/{first}", Ct)).StatusCode);
        Assert.Contains("Lumen Kitchens has withdrawn its offer", TextOf("Lumen Kitchens is no longer hiring you"));
        Mailer.Clear();

        var second = await Offer();
        await As("user_1").PostAsJsonAsync($"/v1/me/buyouts/{second}", new { accept = true }, Ct);
        Assert.Contains("/hire?tab=payments", TextOf("Ana said yes to being hired"));
        Assert.Contains("hired permanently somewhere else", TextOf("Ana cannot start: Rival cover"));
        Assert.Equal(HttpStatusCode.Conflict, (await Sam.DeleteAsync($"/v1/me/buyouts/{second}", Ct)).StatusCode);

        _clock.Advance(TimeSpan.FromDays(2));
        await Tick();
        Assert.DoesNotContain("Ana is waiting for $1,500", Subjects);
        _clock.Advance(TimeSpan.FromDays(2));
        await Tick();
        await Tick();
        Assert.Single(Subjects, s => s == "Ana is waiting for $1,500");

        await Write(async db => await db.Accounts.AddAsync(new AccountEntity { ClerkUserId = "user_root", Role = JobRotator.Api.Domain.Role.Admin }, Ct));
        Assert.Equal(HttpStatusCode.Forbidden, (await Sam.DeleteAsync($"/v1/admin/buyouts/{second}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As("user_root").DeleteAsync($"/v1/admin/buyouts/{second}", Ct)).StatusCode);
        Assert.Equal("placed", await Status("user_1"));
        Assert.Contains("has not gone ahead", TextOf("Lumen Kitchens is no longer hiring you"));
        Assert.Equal(HttpStatusCode.NotFound, (await As("user_root").DeleteAsync($"/v1/admin/buyouts/{second}", Ct)).StatusCode);
    }

    [Fact]
    public async Task People_are_reminded_once_to_sign_and_about_a_certificate_that_is_about_to_expire()
    {
        await JoinAs("user_1");
        await JoinAs("user_2");
        var two = await MemberId("user_2");
        await Write(async db =>
        {
            (await db.Members.SingleAsync(m => m.Id == two, Ct)).AgreementVersion = null;
            db.Credentials.Add(new CredentialEntity { Id = Guid.NewGuid(), MemberId = two, Name = "Food handler", Issuer = "City", Year = "2024", Expires = Today.AddDays(20) });
            db.Credentials.Add(new CredentialEntity { Id = Guid.NewGuid(), MemberId = two, Name = "First aid", Issuer = "City", Year = "2024", Expires = Today.AddDays(200) });
        });
        Mailer.Clear();

        await Tick();
        // Signing gets a day's grace after joining; the certificate does not wait.
        Assert.StartsWith("Your Food handler expires", Assert.Single(Subjects));
        _clock.Advance(TimeSpan.FromDays(1.1));
        await Tick();
        await Tick();

        // They signed the first version, so they are asked about the new one.
        Assert.Equal(2, Mailer.Sent.Count);
        Assert.Contains("We have updated the member agreement.", TextOf("Please sign the updated member agreement"));
    }

    [Fact]
    public async Task A_company_gives_a_reference_once_to_someone_who_worked_with_it()
    {
        await RegisterEmployer();
        await RegisterEmployer("user_rival");
        await JoinAs("user_1");
        var role = await PostRole(OneOff(1, 5, "Prep cover"));
        await Accept("user_1", role);
        async Task<JsonElement> Placed() => (await Body(await Sam.GetAsync("/v1/me/placed", Ct))).GetProperty("placed").EnumerateArray().Single();
        var id = (await Placed()).GetProperty("id").GetGuid();
        Task<HttpResponseMessage> Give(string who) => As(who).PostAsync($"/v1/me/placed/{id}/reference", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, (await Give("user_sam")).StatusCode);
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(HttpStatusCode.NotFound, (await Give("user_rival")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Give("user_sam")).StatusCode);

        Assert.True((await Placed()).GetProperty("reference").GetBoolean());
        Assert.True((await Me("user_1")).GetProperty("member").GetProperty("placements")[0].GetProperty("reference").GetBoolean());
        Assert.Contains("Lumen Kitchens gave you a reference", Subjects);
        Assert.Equal(HttpStatusCode.Conflict, (await Give("user_sam")).StatusCode);
    }

    [Fact]
    public async Task Staff_say_why_a_certificate_was_not_accepted_and_mark_messages_as_dealt_with()
    {
        await JoinAs("user_1");
        var one = await MemberId("user_1");
        var (certificate, message) = (Guid.NewGuid(), Guid.NewGuid());
        await Write(db =>
        {
            db.Accounts.Add(new AccountEntity { ClerkUserId = "user_root", Role = JobRotator.Api.Domain.Role.Admin });
            db.Credentials.Add(new CredentialEntity { Id = certificate, MemberId = one, Name = "Food handler", Issuer = "City", Year = "2024", ProofKey = "proof/x", UploadedAt = _clock.GetUtcNow() });
            db.Submissions.Add(new SubmissionEntity { Id = message, Kind = "contact", Payload = "{}", CreatedAt = _clock.GetUtcNow() });
            return Task.CompletedTask;
        });
        var root = As("user_root");
        Task<HttpResponseMessage> Check(object body) => root.PostAsJsonAsync($"/v1/admin/credentials/{certificate}/verify", body, Ct);
        async Task<JsonElement> Mine() => (await Me("user_1")).GetProperty("member").GetProperty("credentials")[0].GetProperty("rejectedReason");

        Assert.Equal(HttpStatusCode.OK, (await Check(new { verified = false, reason = "The photo is too blurry to read." })).StatusCode);
        Assert.Equal("The photo is too blurry to read.", (await Mine()).GetString());
        Assert.Contains("too blurry", TextOf("We could not accept your Food handler"));
        Assert.Equal(HttpStatusCode.OK, (await Check(new { verified = true })).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Mine()).ValueKind);

        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_1").PatchAsJsonAsync($"/v1/admin/submissions/{message}", new { handled = true }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await root.PatchAsJsonAsync($"/v1/admin/submissions/{message}", new { handled = true }, Ct)).StatusCode);
        Assert.Equal(JsonValueKind.String, (await Body(await root.GetAsync("/v1/admin/submissions", Ct))).GetProperty("submissions")[0].GetProperty("handledAt").ValueKind);
    }
}
