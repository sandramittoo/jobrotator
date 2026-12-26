using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

/// <summary>Resumes: a member keeping one, and the companies that may and may not open it, from a line or a job board application.</summary>
[Collection(PostgresFixture.Collection)]
public class CandidatesTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Clerk.Clear();
        factory.Mailer.Clear();
        factory.Storage.Clear();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[200]];

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private static MultipartFormDataContent File(byte[] bytes, string fileName = "ana.pdf", string field = "file")
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new MultipartFormDataContent { { part, field, fileName } };
    }

    private Task<HttpResponseMessage> UploadAsync(string clerkId) => As(clerkId).PostAsync("/v1/me/member/resume", File(Pdf), Ct);

    private async Task<Guid> MemberIdAsync(string clerkId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Accounts.AsNoTracking().SingleAsync(a => a.ClerkUserId == clerkId, Ct)).MemberId!.Value;
    }

    /// <summary>An opening of the employer's with one person in its line. Written straight to the tables: the rules have their own tests.</summary>
    private async Task<Guid> OpeningWithAsync(
        string employer, Guid memberId, bool rotation, QueueState state = QueueState.Waiting, OpeningStatus status = OpeningStatus.Open)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var employerId = (await db.Accounts.SingleAsync(a => a.ClerkUserId == employer, Ct)).EmployerId!.Value;
        var row = new OpeningEntity
        {
            Id = Guid.NewGuid(), EmployerId = employerId, Title = "Line cook", Field = Category.Culinary, Kind = WorkKind.Temporary,
            Location = Location.Toronto, Workplace = Workplace.OnSite, Hours = OpeningHours.Full, Start = new DateOnly(2027, 3, 1),
            PayAmount = 2000, PayPeriod = PayPeriod.Hour, Summary = "Evenings.", Status = status, Posted = DateTimeOffset.UtcNow, Origin = Origin.Posted,
            GroupSize = rotation ? 5 : null, StintWeeks = rotation ? 2 : null,
        };
        row.QueueEntries.Add(new QueueEntryEntity
        {
            OpeningId = row.Id, MemberId = memberId, State = state, OfferedAt = state == QueueState.Waiting ? null : DateTimeOffset.UtcNow,
        });
        db.Openings.Add(row);
        await db.SaveChangesAsync(Ct);
        return row.Id;
    }

    [Fact]
    public async Task A_member_keeps_one_resume_replaces_it_and_removes_it()
    {
        await factory.SeedAccountAsync("m1", Role.Member);

        var res = await UploadAsync("m1");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("ana.pdf", (await Body(res)).GetProperty("resume").GetProperty("name").GetString());
        var first = Assert.Single(factory.Storage.Keys);
        Assert.Equal("ana.pdf", (await Body(await As("m1").GetAsync("/v1/me/member", Ct))).GetProperty("member").GetProperty("resume").GetProperty("name").GetString());

        // A new file replaces the old one, which is deleted.
        await UploadAsync("m1");
        Assert.NotEqual(first, Assert.Single(factory.Storage.Keys));
        var own = await As("m1").GetAsync("/v1/me/member/resume", Ct);
        Assert.Equal(Pdf, await own.Content.ReadAsByteArrayAsync(Ct));
        // Sent by the API as it was found to be on upload, and not kept by the browser.
        Assert.Equal(("application/pdf", true, "nosniff"), (own.Content.Headers.ContentType?.MediaType, own.Headers.CacheControl!.NoStore, Assert.Single(own.Headers.GetValues("X-Content-Type-Options"))));

        // A file that has gone from the store is a plain 404, not a broken download.
        await factory.Storage.DeleteAsync(Assert.Single(factory.Storage.Keys), Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await As("m1").GetAsync("/v1/me/member/resume", Ct)).StatusCode);
        await UploadAsync("m1");

        Assert.Equal(HttpStatusCode.OK, (await As("m1").DeleteAsync("/v1/me/member/resume", Ct)).StatusCode);
        Assert.Empty(factory.Storage.Keys);
        Assert.Equal(HttpStatusCode.NotFound, (await As("m1").GetAsync("/v1/me/member/resume", Ct)).StatusCode);
    }

    [Fact]
    public async Task Anyone_with_the_card_can_open_the_resume_until_the_member_takes_it_off()
    {
        await factory.SeedAccountAsync("m1", Role.Member);
        var token = (await Body(await As("m1").GetAsync("/v1/me/member/card", Ct))).GetProperty("token").GetString()!;
        var visitor = factory.CreateClient();
        async Task<(bool OnFile, bool OnCard)> CardAsync()
        {
            var card = (await Body(await visitor.GetAsync($"/v1/cards/{token}", Ct))).GetProperty("card");
            return (card.GetProperty("resumeOnFile").GetBoolean(), card.GetProperty("resumeOnCard").GetBoolean());
        }
        Task<HttpResponseMessage> ShowAsync(object body) => As("m1").PatchAsJsonAsync("/v1/me/member/resume", body, Ct);

        // Nothing uploaded, so nothing to show or to switch on.
        Assert.Equal((false, false), await CardAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/v1/cards/{token}/resume", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ShowAsync(new { onCard = true })).StatusCode);

        await UploadAsync("m1");
        Assert.Equal((true, true), await CardAsync());
        var res = await visitor.GetAsync($"/v1/cards/{token}/resume", Ct);
        Assert.Equal(Pdf, await res.Content.ReadAsByteArrayAsync(Ct));
        Assert.True(res.Headers.CacheControl!.NoStore);
        var id = await MemberIdAsync("m1");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var read = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLog.AsNoTracking().SingleAsync(a => a.Action == "resume.read", Ct);
            Assert.Equal(("card", id.ToString()), (read.ActorClerkId, read.Target));
        }

        // Taken off the card, it stays off when the file is replaced, and the card still says there is one.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ShowAsync(new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ShowAsync(new { onCard = false })).StatusCode);
        await UploadAsync("m1");
        Assert.Equal((true, false), await CardAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/v1/cards/{token}/resume", Ct)).StatusCode);

        // A new code retires the old one for the file too.
        await ShowAsync(new { onCard = true });
        await As("m1").PostAsync("/v1/me/member/card/reset", null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/v1/cards/{token}/resume", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_resume_must_be_a_real_pdf_or_word_file()
    {
        await factory.SeedAccountAsync("m1", Role.Member);

        var renamed = await As("m1").PostAsync("/v1/me/member/resume", File("not a pdf"u8.ToArray()), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, renamed.StatusCode);
        Assert.True((await Body(renamed)).GetProperty("errors").TryGetProperty("file", out _));
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await As("m1").PostAsync("/v1/me/member/resume", new MultipartFormDataContent { { new StringContent("x"), "other" } }, Ct)).StatusCode);
        Assert.Empty(factory.Storage.Keys);
    }

    [Fact]
    public async Task A_company_opens_the_resumes_in_its_rotation_line_and_each_read_is_recorded()
    {
        await factory.SeedAccountAsync("m1", Role.Member);
        await factory.SeedAccountAsync("sam", Role.Employer);
        await factory.SeedAccountAsync("eve", Role.Employer);
        await UploadAsync("m1");
        var member = await MemberIdAsync("m1");
        var role = await OpeningWithAsync("sam", member, rotation: true);

        var line = (await Body(await As("sam").GetAsync($"/v1/me/openings/{role}/line", Ct))).GetProperty("line")[0];
        Assert.True(line.GetProperty("hasResume").GetBoolean());
        var res = await As("sam").GetAsync($"/v1/me/openings/{role}/candidates/{member}/resume", Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(Pdf, await res.Content.ReadAsByteArrayAsync(Ct));

        // Not another company, not through an opening they are not in, and not a member.
        Assert.Equal(HttpStatusCode.NotFound, (await As("eve").GetAsync($"/v1/me/openings/{role}/candidates/{member}/resume", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As("sam").GetAsync($"/v1/me/openings/{role}/candidates/{Guid.NewGuid()}/resume", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("m1").GetAsync($"/v1/me/openings/{role}/candidates/{member}/resume", Ct)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var read = Assert.Single(await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLog.AsNoTracking().Where(a => a.Action == "resume.read").ToListAsync(Ct));
        Assert.Equal(("sam", $"{role}:{member}"), (read.ActorClerkId, read.Target));
    }

    [Theory]
    [InlineData(QueueState.Waiting, OpeningStatus.Open, false)]
    [InlineData(QueueState.Offered, OpeningStatus.Open, true)]
    [InlineData(QueueState.Accepted, OpeningStatus.Filled, true)]
    [InlineData(QueueState.Declined, OpeningStatus.Closed, false)]
    public async Task On_a_one_off_line_a_resume_opens_once_offered_and_closes_with_the_role(QueueState state, OpeningStatus status, bool opens)
    {
        await factory.SeedAccountAsync("m1", Role.Member);
        await factory.SeedAccountAsync("sam", Role.Employer);
        await UploadAsync("m1");
        var member = await MemberIdAsync("m1");
        var job = await OpeningWithAsync("sam", member, rotation: false, state, status);

        var line = (await Body(await As("sam").GetAsync($"/v1/me/openings/{job}/line", Ct))).GetProperty("line")[0];
        Assert.Equal(opens, line.GetProperty("hasResume").GetBoolean());
        var res = await As("sam").GetAsync($"/v1/me/openings/{job}/candidates/{member}/resume", Ct);
        Assert.Equal(opens ? HttpStatusCode.OK : HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Someone_who_applies_from_the_job_board_shows_with_their_cv_to_that_company_only()
    {
        await factory.SeedAccountAsync("m1", Role.Member);
        await factory.SeedAccountAsync("sam", Role.Employer);
        await factory.SeedAccountAsync("eve", Role.Employer);
        var job = await OpeningWithAsync("sam", await MemberIdAsync("m1"), rotation: true);
        var other = await OpeningWithAsync("eve", await MemberIdAsync("m1"), rotation: true);

        var form = File(Pdf, field: "cv");
        foreach (var (key, value) in new[] { ("jobId", job.ToString()), ("name", "Bo Applicant"), ("email", "bo@example.test"), ("phone", "416 555 0123"), ("coverNote", "I can start Monday."), ("consent", "on") })
            form.Add(new StringContent(value), key);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().PostAsync("/v1/applications", form, Ct)).StatusCode);

        var mine = (await Body(await As("sam").GetAsync("/v1/me/openings", Ct))).GetProperty("openings")[0];
        Assert.Equal(1, mine.GetProperty("applications").GetInt32());
        var applicant = Assert.Single((await Body(await As("sam").GetAsync($"/v1/me/openings/{job}/applications", Ct))).GetProperty("applications").EnumerateArray());
        Assert.Equal("Bo Applicant", applicant.GetProperty("name").GetString());
        Assert.True(applicant.GetProperty("hasCv").GetBoolean());
        var id = applicant.GetProperty("id").GetGuid();
        Assert.Equal(Pdf, await (await As("sam").GetAsync($"/v1/me/openings/{job}/applications/{id}/cv", Ct)).Content.ReadAsByteArrayAsync(Ct));

        Assert.Equal(HttpStatusCode.NotFound, (await As("eve").GetAsync($"/v1/me/openings/{job}/applications", Ct)).StatusCode);
        // Not through her own opening either: the application was not to it.
        Assert.Equal(HttpStatusCode.NotFound, (await As("eve").GetAsync($"/v1/me/openings/{other}/applications/{id}/cv", Ct)).StatusCode);
        Assert.Empty((await Body(await As("eve").GetAsync($"/v1/me/openings/{other}/applications", Ct))).GetProperty("applications").EnumerateArray());
    }
}
