using System.Net;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class PublicTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Acme = Fixtures.Id(200);
    private static readonly Guid Plain = Fixtures.Id(110);
    private static readonly Guid Featured = Fixtures.Id(111);
    private static readonly Guid LapsedFeature = Fixtures.Id(112);
    private static readonly Guid Newest = Fixtures.Id(113);
    private static readonly Guid Seeded = Fixtures.Id(114);
    private static readonly Guid Filled = Fixtures.Id(115);
    private static readonly Guid Paused = Fixtures.Id(116);

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A client whose server clock is Fixtures.Now, so "featured until" is judged against a known moment.</summary>
    private HttpClient Anonymous() => factory
        .WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(new FakeTimeProvider(Fixtures.Now))))
        .CreateClient();

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private static OpeningEntity Opening(Guid id, string title, OpeningStatus status = OpeningStatus.Open, Origin origin = Origin.Posted, int postedDaysAgo = 5) => new()
    {
        Id = id,
        EmployerId = Acme,
        Title = title,
        Field = Category.CustomerService,
        Kind = WorkKind.Cover,
        CoverReason = CoverReason.SickDay,
        Location = Location.Toronto,
        Workplace = Workplace.OnSite,
        Hours = OpeningHours.Full,
        Start = Fixtures.Today.AddDays(10),
        Spots = 1,
        Status = status,
        Posted = Fixtures.Now.AddDays(-postedDaysAgo),
        Origin = origin,
        PayAmount = 2200,
        PayPeriod = PayPeriod.Hour,
        Summary = "Cover the front desk.",
        Requirements = ["Friendly manner"],
        RequiredCredentials = ["First Aid"],
    };

    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(new EmployerEntity { Id = Acme, Name = "Acme Kitchen", Contact = "Boss Person", Email = "boss@acme.example.test", Location = Location.Toronto, Joined = Fixtures.Now });
        var featured = Opening(Featured, "Featured", postedDaysAgo: 9);
        featured.FeaturedUntil = Fixtures.Now.AddDays(1);
        var lapsed = Opening(LapsedFeature, "Lapsed feature", postedDaysAgo: 8);
        lapsed.FeaturedUntil = Fixtures.Now.AddDays(-1);
        db.Openings.AddRange(
            Opening(Plain, "Plain", postedDaysAgo: 5),
            featured,
            lapsed,
            Opening(Newest, "Newest", postedDaysAgo: 1),
            Opening(Seeded, "Seeded", origin: Origin.Seed),
            Opening(Filled, "Filled", OpeningStatus.Filled),
            Opening(Paused, "Paused", OpeningStatus.Paused));
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Lists_only_open_posted()
    {
        await SeedAsync();
        var res = await Anonymous().GetAsync("/v1/jobs", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        var titles = body.GetProperty("jobs").EnumerateArray().Select(j => j.GetProperty("title").GetString()).ToHashSet();
        Assert.Equal(new HashSet<string?> { "Plain", "Featured", "Lapsed feature", "Newest" }, titles);
        Assert.Equal("public, max-age=60", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Listing_has_no_queue()
    {
        await SeedAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Members.Add(new MemberEntity { AgreementVersion = SampleAgreement.Version, AgreementName = "Test Member", AgreementSignedAt = Fixtures.Now, PhoneE164 = TestJoining.NextE164(), PhoneVerifiedAt = Fixtures.Now, Id = Fixtures.Id(1), Name = "Ada Secret", Email = "ada@secret.example.test", Location = Location.Toronto, Kinds = [WorkKind.Cover], Hours = Hours.Either, AvailableFrom = Fixtures.Today, Plan = MembershipId.Standard, Status = MemberStatus.Available, Joined = Fixtures.Now });
        db.QueueEntries.Add(new QueueEntryEntity { OpeningId = Plain, MemberId = Fixtures.Id(1), State = QueueState.Waiting });
        await db.SaveChangesAsync(Ct);

        var res = await Anonymous().GetAsync("/v1/jobs", Ct);
        var raw = await res.Content.ReadAsStringAsync(Ct);

        Assert.DoesNotContain("queue", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Fixtures.Id(1).ToString(), raw);
        Assert.DoesNotContain("secret", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("boss@acme", raw);
        Assert.DoesNotContain("Boss Person", raw);
        Assert.DoesNotContain(Acme.ToString(), raw);
    }

    [Fact]
    public async Task Featured_first()
    {
        await SeedAsync();
        var body = await Body(await Anonymous().GetAsync("/v1/jobs", Ct));
        var titles = body.GetProperty("jobs").EnumerateArray().Select(j => j.GetProperty("title").GetString()).ToArray();
        // Featured, then newest first; a feature that has lapsed is just an ordinary job.
        Assert.Equal(["Featured", "Newest", "Plain", "Lapsed feature"], titles);
        Assert.Equal(["Featured"], body.GetProperty("jobs").EnumerateArray().Where(j => j.GetProperty("featured").GetBoolean()).Select(j => j.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Listing_matches_the_site_job_shape()
    {
        await SeedAsync();
        var body = await Body(await Anonymous().GetAsync($"/v1/jobs/{Plain}", Ct));
        var job = body.GetProperty("job");

        Assert.Equal(Plain.ToString(), job.GetProperty("id").GetString());
        Assert.Equal("Acme Kitchen", job.GetProperty("company").GetString());
        Assert.Equal("Toronto", job.GetProperty("location").GetString());
        Assert.Equal("On-site", job.GetProperty("workplace").GetString());
        Assert.Equal("Rotational", job.GetProperty("type").GetString());
        Assert.Equal("Customer Service", job.GetProperty("category").GetString());
        Assert.Equal(2200, job.GetProperty("salary").GetProperty("minCents").GetInt64());
        Assert.Equal(2200, job.GetProperty("salary").GetProperty("maxCents").GetInt64());
        Assert.Equal("hour", job.GetProperty("salary").GetProperty("period").GetString());
        Assert.Equal("2026-12-12", job.GetProperty("posted").GetString());
        Assert.Equal("Cover the front desk.", job.GetProperty("summary").GetString());
        Assert.Empty(job.GetProperty("responsibilities").EnumerateArray());
        Assert.Equal(["First Aid (required)", "Friendly manner"], job.GetProperty("requirements").EnumerateArray().Select(r => r.GetString()).ToArray());
    }

    [Fact]
    public async Task Posted_is_the_toronto_date()
    {
        await SeedAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Openings.FindAsync([Plain], Ct);
            // 23:30 on 17 Dec in Toronto (UTC-5) is already 18 Dec in UTC.
            row!.Posted = new DateTimeOffset(2026, 12, 18, 4, 30, 0, TimeSpan.Zero);
            await db.SaveChangesAsync(Ct);
        }

        var job = (await Body(await Anonymous().GetAsync($"/v1/jobs/{Plain}", Ct))).GetProperty("job");
        Assert.Equal("2026-12-17", job.GetProperty("posted").GetString());
    }

    [Theory]
    [InlineData(WorkKind.Contract, OpeningHours.Full, "Contract")]
    [InlineData(WorkKind.Permanent, OpeningHours.Full, "Full-time")]
    [InlineData(WorkKind.Permanent, OpeningHours.Part, "Part-time")]
    [InlineData(WorkKind.Temporary, OpeningHours.Full, "Rotational")]
    public async Task Type_comes_from_kind_and_hours(WorkKind kind, OpeningHours hours, string expected)
    {
        await SeedAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Openings.FindAsync([Plain], Ct);
            row!.Kind = kind;
            row.Hours = hours;
            row.PayAmount = null;
            row.PayPeriod = null;
            await db.SaveChangesAsync(Ct);
        }

        var job = (await Body(await Anonymous().GetAsync($"/v1/jobs/{Plain}", Ct))).GetProperty("job");
        Assert.Equal(expected, job.GetProperty("type").GetString());
        Assert.False(job.TryGetProperty("salary", out var s) && s.ValueKind != JsonValueKind.Null);
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000114")]
    [InlineData("00000000-0000-0000-0000-000000000115")]
    [InlineData("00000000-0000-0000-0000-000000000116")]
    [InlineData("00000000-0000-0000-0000-000000000999")]
    public async Task Detail_hides_anything_not_open_and_posted(string id)
    {
        await SeedAsync();
        var res = await Anonymous().GetAsync($"/v1/jobs/{id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
        Assert.NotEqual("public, max-age=60", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Listing_is_bounded()
    {
        await SeedAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 210; i++) db.Openings.Add(Opening(Guid.NewGuid(), $"Bulk {i}", postedDaysAgo: 20));
            await db.SaveChangesAsync(Ct);
        }

        var body = await Body(await Anonymous().GetAsync("/v1/jobs", Ct));
        Assert.Equal(200, body.GetProperty("jobs").GetArrayLength());
    }
}
