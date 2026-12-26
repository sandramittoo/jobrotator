using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

/// <summary>The agreement members sign after joining, the one-account-per-phone check, and the QR card.</summary>
[Collection(PostgresFixture.Collection)]
public class TrustTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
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

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private static object Join(string phone, string name = "Ada Member") => new
    {
        name,
        email = "ignored@example.test",
        phone,
        location = "Toronto",
        anyLocation = false,
        headline = "Line cook",
        about = "",
        skills = new[] { new { field = "Culinary", title = "Line cook", years = 5 } },
        kinds = new[] { "cover" },
        hours = "either",
        availableFrom = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
        groups = Array.Empty<string>(),
        referredBy = "",
        plan = "standard",
    };

    /// <summary>Joins with a verified email and the given phone, which Clerk has not confirmed unless <paramref name="confirmed"/>.</summary>
    private async Task<JsonElement> JoinAsync(string clerkId, string phone, bool confirmed = false, string name = "Ada Member")
    {
        factory.Clerk.Contacts[clerkId] = new ClerkContact($"{clerkId}@example.test", confirmed ? [PhoneNumbers.ToE164(phone)!] : []);
        var res = await As(clerkId).PostAsJsonAsync("/v1/members", Join(phone, name), Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await Body(res)).GetProperty("member");
    }

    private async Task<Guid> OpenOpeningAsync()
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
            Spots = 1,
            Status = OpeningStatus.Open,
            Posted = DateTimeOffset.UtcNow,
            Origin = Origin.Posted,
        });
        await db.SaveChangesAsync(Ct);
        return openingId;
    }

    private async Task<int> LineCountAsync(string clerkId) =>
        (await Body(await As(clerkId).GetAsync("/v1/me/member", Ct))).GetProperty("lines").GetArrayLength();

    [Fact]
    public async Task The_agreement_is_public_and_starts_at_the_sample()
    {
        var res = await factory.CreateClient().GetAsync("/v1/agreement", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var agreement = (await Body(res)).GetProperty("agreement");
        Assert.Equal(SampleAgreement.Version, agreement.GetProperty("version").GetInt32());
        Assert.Equal(SampleAgreement.Title, agreement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_new_member_is_offered_nothing_until_they_finish_joining()
    {
        await OpenOpeningAsync();
        var member = await JoinAsync("user_ada", "416-555-0100");
        Assert.Equal(JsonValueKind.Null, member.GetProperty("agreement").ValueKind);
        Assert.Equal(JsonValueKind.Null, member.GetProperty("phoneVerifiedAt").ValueKind);
        Assert.Equal(0, await LineCountAsync("user_ada"));

        var signed = await As("user_ada").SignAgreementAsync("  ada   MEMBER ", Ct);
        Assert.Equal("ada MEMBER", signed.GetProperty("agreement").GetProperty("signedName").GetString());
        // The signature alone is enough while phone numbers are not checked.
        Assert.Equal(TrustRules.PhoneCheck ? 0 : 1, await LineCountAsync("user_ada"));

        // Clerk has now confirmed the number by text.
        factory.Clerk.Contacts["user_ada"] = new ClerkContact("user_ada@example.test", ["+14165550100"]);
        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/phone", new { phone = "(416) 555-0100" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.NotEqual(JsonValueKind.Null, (await Body(res)).GetProperty("member").GetProperty("phoneVerifiedAt").ValueKind);
        Assert.Equal(1, await LineCountAsync("user_ada"));
    }

    [Fact]
    public async Task A_number_clerk_already_confirmed_counts_at_join()
    {
        var member = await JoinAsync("user_ada", "416-555-0100", confirmed: true);

        Assert.NotEqual(JsonValueKind.Null, member.GetProperty("phoneVerifiedAt").ValueKind);
    }

    [Fact]
    public async Task The_email_comes_from_clerk_not_the_body()
    {
        var member = await JoinAsync("user_ada", "416-555-0100");

        Assert.Equal("user_ada@example.test", member.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Joining_without_a_verified_email_is_400()
    {
        factory.Clerk.Contacts["user_ada"] = new ClerkContact(null, []);

        var res = await As("user_ada").PostAsJsonAsync("/v1/members", Join("416-555-0100"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Empty(factory.Clerk.Roles);
    }

    [Fact]
    public async Task A_signature_that_is_not_the_profile_name_is_422()
    {
        await JoinAsync("user_ada", "416-555-0100");

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/agreement", new { version = 1, signedName = "Someone Else" }, Ct);

        Assert.Equal((HttpStatusCode)422, res.StatusCode);
        Assert.True((await Body(res)).GetProperty("errors").TryGetProperty("signedName", out _));
    }

    [Fact]
    public async Task Signing_a_version_that_is_not_current_is_409()
    {
        await JoinAsync("user_ada", "416-555-0100");

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/agreement", new { version = 7, signedName = "Ada Member" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Signing_keeps_where_it_came_from_for_staff_but_never_sends_it()
    {
        await JoinAsync("user_ada", "416-555-0100");
        var client = As("user_ada");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TestBrowser/1.0");

        var res = await client.PostAsJsonAsync("/v1/me/member/agreement", new { version = 1, signedName = "Ada Member" }, Ct);

        var text = await res.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("TestBrowser", text);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.Members.AsNoTracking().SingleAsync(Ct);
        Assert.Equal("TestBrowser/1.0", row.AgreementUserAgent);
        Assert.Equal(1, row.AgreementVersion);
        var kept = Assert.Single(await db.AgreementSignatures.AsNoTracking().ToListAsync(Ct));
        Assert.Equal(("Ada Member", 1, "TestBrowser/1.0"), (kept.SignedName, kept.Version, kept.UserAgent));
        Assert.Contains(await db.AuditLog.AsNoTracking().ToListAsync(Ct), a => a.Action == "member.agreement.signed");
    }

    [Fact]
    public async Task A_number_clerk_has_not_confirmed_is_409()
    {
        await JoinAsync("user_ada", "416-555-0100");

        var res = await As("user_ada").PostAsJsonAsync("/v1/me/member/phone", new { phone = "416-555-0100" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task A_second_account_with_the_same_number_is_refused_at_join()
    {
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);

        factory.Clerk.Contacts["user_bob"] = new ClerkContact("user_bob@example.test", ["+14165550100"]);
        var res = await As("user_bob").PostAsJsonAsync("/v1/members", Join("+1 416 555 0100", "Bob Member"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("one account", (await Body(res)).GetProperty("message").GetString());
        Assert.DoesNotContain(factory.Clerk.Roles, r => r.ClerkId == "user_bob");
    }

    [Fact]
    public async Task A_second_account_cannot_confirm_a_number_already_in_use()
    {
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);
        await JoinAsync("user_bob", "416-555-0199", name: "Bob Member");

        factory.Clerk.Contacts["user_bob"] = new ClerkContact("user_bob@example.test", ["+14165550100"]);
        var res = await As("user_bob").PostAsJsonAsync("/v1/me/member/phone", new { phone = "416.555.0100" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Changing_the_number_needs_confirming_again()
    {
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);

        var same = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { phone = "(416) 555-0100" }, Ct);
        Assert.NotEqual(JsonValueKind.Null, (await Body(same)).GetProperty("member").GetProperty("phoneVerifiedAt").ValueKind);

        var changed = await As("user_ada").PatchAsJsonAsync("/v1/me/member", new { phone = "416-555-0177" }, Ct);
        Assert.Equal(JsonValueKind.Null, (await Body(changed)).GetProperty("member").GetProperty("phoneVerifiedAt").ValueKind);
    }

    [Fact]
    public async Task The_card_shows_the_working_profile_and_nothing_private()
    {
        var id = (await JoinAsync("user_ada", "416-555-0100", confirmed: true, name: "Ada Lovelace")).GetProperty("id").GetGuid();
        await As("user_ada").SignAgreementAsync("Ada Lovelace", Ct);
        var today = BusinessClock.Today(DateTimeOffset.UtcNow);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Members.SingleAsync(m => m.Id == id, Ct);
            row.About = "Calm on a rush from 2019 - 2024. Call 416 555 0100 or ada@home.test.";
            row.Groups = [Group.FairChance];
            row.ReferredBy = "Grace Hopper";
            row.AvailableFrom = today.AddDays(9);
            PlacementEntity Work(string title, int from, int? to, bool reference = false) => new()
            {
                Id = Guid.NewGuid(), MemberId = id, Title = title, EmployerName = "Lumen Kitchens",
                Start = today.AddDays(from), End = to is { } t ? today.AddDays(t) : null, Reference = reference,
            };
            // Two turns of one rotation, a job on now that overlaps nothing, and one still to come.
            db.Placements.AddRange(Work("Prep cook", -40, -31), Work("Prep cook", -20, -11, reference: true), Work("Line cook", -1, 5), Work("Secret supper", 30, 31));
            db.Credentials.AddRange(
                new CredentialEntity { Id = Guid.NewGuid(), MemberId = id, Kind = CredentialKind.Certificate, Name = "Smart Serve", Issuer = "Smart Serve Ontario", Year = "2024", Verified = false },
                new CredentialEntity { Id = Guid.NewGuid(), MemberId = id, Kind = CredentialKind.Certificate, Name = "Working at Heights", Issuer = "IHSA", Year = "2023", Verified = true });
            await db.SaveChangesAsync(Ct);
        }
        var token = (await Body(await As("user_ada").GetAsync("/v1/me/member/card", Ct))).GetProperty("token").GetString()!;
        Assert.Equal(22, token.Length);

        var res = await factory.CreateClient().GetAsync($"/v1/cards/{token}", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync(Ct);
        foreach (var s in new[] { "Lovelace", "user_ada@example.test", "ada@home.test", "555-0100", "555 0100", "+1416", "plan", "groups", "fair", "Hopper", "Secret supper" })
            Assert.DoesNotContain(s, text);
        var card = JsonDocument.Parse(text).RootElement.GetProperty("card");
        Assert.Equal("Ada L.", card.GetProperty("name").GetString());
        Assert.True(card.GetProperty("phoneVerified").GetBoolean());
        Assert.Equal(1, card.GetProperty("agreementVersion").GetInt32());
        Assert.Equal("Line cook", card.GetProperty("headline").GetString());
        Assert.Equal("Calm on a rush from 2019 - 2024. Call [hidden] or [hidden].", card.GetProperty("about").GetString());
        Assert.Equal("Toronto", card.GetProperty("location").GetString());
        Assert.Equal(5, card.GetProperty("skills")[0].GetProperty("years").GetInt32());
        Assert.Equal(today.AddDays(9).ToString("yyyy-MM-dd"), card.GetProperty("availableFrom").GetString());
        Assert.False(card.GetProperty("resumeOnFile").GetBoolean());
        Assert.Equal(["Working at Heights", "Smart Serve"], card.GetProperty("credentials").EnumerateArray().Select(c => c.GetProperty("name").GetString()!));
        Assert.Equal([true, false], card.GetProperty("credentials").EnumerateArray().Select(c => c.GetProperty("verified").GetBoolean()));

        var work = card.GetProperty("work");
        Assert.Equal(["Line cook", "Prep cook"], work.EnumerateArray().Select(w => w.GetProperty("title").GetString()!));
        Assert.Equal(JsonValueKind.Null, work[0].GetProperty("end").ValueKind);
        Assert.Equal(2, work[1].GetProperty("stints").GetInt32());
        Assert.True(work[1].GetProperty("reference").GetBoolean());
        Assert.Equal(3, card.GetProperty("placements").GetInt32());
        Assert.Equal(1, card.GetProperty("references").GetInt32());
        Assert.Equal(22, card.GetProperty("daysWorked").GetInt32());

        // The same code every time until the member asks for a new one.
        Assert.Equal(token, (await Body(await As("user_ada").GetAsync("/v1/me/member/card", Ct))).GetProperty("token").GetString());
    }

    [Fact]
    public async Task A_new_card_code_retires_the_old_one()
    {
        await JoinAsync("user_ada", "416-555-0100");
        var old = (await Body(await As("user_ada").GetAsync("/v1/me/member/card", Ct))).GetProperty("token").GetString()!;

        var res = await As("user_ada").PostAsync("/v1/me/member/card/reset", null, Ct);

        var fresh = (await Body(res)).GetProperty("token").GetString()!;
        Assert.NotEqual(old, fresh);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/v1/cards/{old}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync($"/v1/cards/{fresh}", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAA..")]
    public async Task An_unknown_or_malformed_card_is_404(string token)
    {
        var res = await factory.CreateClient().GetAsync($"/v1/cards/{token}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Staff_publish_a_new_version_and_members_sign_that_one()
    {
        await factory.SeedAccountAsync("user_staff", Role.Admin);
        var res = await As("user_staff").PostAsJsonAsync("/v1/admin/agreement",
            new { title = "Member agreement", body = new string('x', 60) }, Ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal(2, (await Body(res)).GetProperty("agreement").GetProperty("version").GetInt32());
        Assert.Equal(2, (await Body(await factory.CreateClient().GetAsync("/v1/agreement", Ct))).GetProperty("agreement").GetProperty("version").GetInt32());

        await JoinAsync("user_ada", "416-555-0100");
        var stale = await As("user_ada").PostAsJsonAsync("/v1/me/member/agreement", new { version = 1, signedName = "Ada Member" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var current = await As("user_ada").PostAsJsonAsync("/v1/me/member/agreement", new { version = 2, signedName = "Ada Member" }, Ct);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);

        // The old version stays readable, so what anyone signed can always be shown.
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/v1/agreements/1", Ct)).StatusCode);
    }

    [Fact]
    public async Task One_account_making_too_many_changes_gets_a_429_and_others_do_not()
    {
        await using var strict = factory.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["WRITES_PER_MINUTE"] = "2" })));
        await JoinAsync("user_ada", "416-555-0100");
        await JoinAsync("user_bob", "416-555-0199", name: "Bob Member");
        var ada = strict.CreateClient().SignedInAs("user_ada");

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await ada.PatchAsJsonAsync("/v1/me/member", new { headline = $"Cook {i}" }, Ct)).StatusCode);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        // Reads still work, and another account has its own allowance.
        Assert.Equal(HttpStatusCode.OK, (await ada.GetAsync("/v1/me/member", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await strict.CreateClient().SignedInAs("user_bob").PatchAsJsonAsync("/v1/me/member", new { headline = "Baker" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_version_everyone_must_sign_holds_every_yes_until_people_sign_it()
    {
        await factory.SeedAccountAsync("user_staff", Role.Admin);
        await OpenOpeningAsync();
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);
        await As("user_ada").SignAgreementAsync("Ada Member", Ct);
        Assert.Equal(1, await LineCountAsync("user_ada"));

        var res = await As("user_staff").PostAsJsonAsync("/v1/admin/agreement",
            new { title = "Member agreement", body = new string('x', 60), everyoneSignsAgain = true }, Ct);

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var me = await Body(await As("user_ada").GetAsync("/v1/me/member", Ct));
        Assert.Equal(JsonValueKind.Null, me.GetProperty("member").GetProperty("agreement").ValueKind);
        // The offer she already had stays open, so it is not dumped on the next person (who has not signed either)...
        var line = Assert.Single(me.GetProperty("lines").EnumerateArray());
        Assert.Equal("offered", line.GetProperty("state").GetString());
        var openingId = line.GetProperty("openingId").GetString();
        // ...but a yes waits for her signature.
        var early = await As("user_ada").PostAsJsonAsync($"/v1/me/offers/{openingId}", new { accept = true }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var signed = await As("user_ada").PostAsJsonAsync("/v1/me/member/agreement", new { version = 2, signedName = "Ada Member" }, Ct);
        Assert.Equal(HttpStatusCode.OK, signed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As("user_ada").PostAsJsonAsync($"/v1/me/offers/{openingId}", new { accept = true }, Ct)).StatusCode);

        // Both signatures are on record: setting one aside never deletes it.
        await using var scope = factory.Services.CreateAsyncScope();
        var versions = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AgreementSignatures.AsNoTracking()
            .OrderBy(s => s.Version).Select(s => s.Version).ToListAsync(Ct);
        Assert.Equal([1, 2], versions);
    }

    [Fact]
    public async Task Someone_waiting_in_line_leaves_it_until_they_sign_the_new_version()
    {
        await factory.SeedAccountAsync("user_staff", Role.Admin);
        await OpenOpeningAsync();
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);
        await As("user_ada").SignAgreementAsync("Ada Member", Ct);
        await JoinAsync("user_bob", "416-555-0199", confirmed: true, name: "Bob Member");
        await As("user_bob").SignAgreementAsync("Bob Member", Ct);
        Assert.Equal(1, await LineCountAsync("user_bob"));

        await As("user_staff").PostAsJsonAsync("/v1/admin/agreement",
            new { title = "Member agreement", body = new string('x', 60), everyoneSignsAgain = true }, Ct);

        Assert.Equal(0, await LineCountAsync("user_bob"));
        await As("user_bob").PostAsJsonAsync("/v1/me/member/agreement", new { version = 2, signedName = "Bob Member" }, Ct);
        Assert.Equal(1, await LineCountAsync("user_bob"));
    }

    [Fact]
    public async Task A_wording_fix_keeps_everyones_signature()
    {
        await factory.SeedAccountAsync("user_staff", Role.Admin);
        await JoinAsync("user_ada", "416-555-0100", confirmed: true);
        await As("user_ada").SignAgreementAsync("Ada Member", Ct);

        await As("user_staff").PostAsJsonAsync("/v1/admin/agreement",
            new { title = "Member agreement", body = new string('x', 60), everyoneSignsAgain = false }, Ct);

        var member = (await Body(await As("user_ada").GetAsync("/v1/me/member", Ct))).GetProperty("member");
        Assert.Equal(1, member.GetProperty("agreement").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Only_staff_publish_the_agreement()
    {
        await JoinAsync("user_ada", "416-555-0100");
        var res = await As("user_ada").PostAsJsonAsync("/v1/admin/agreement", new { title = "Mine now", body = new string('x', 60) }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }
}
