using JobRotator.Api.Commands;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Rotation;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public sealed class WorkerTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid EmployerId = Fixtures.Id(200);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(Fixtures.Now);
    private readonly WebApplicationFactory<Program> _app;

    /// <summary>The same app as every other test, but with a clock the test can move (the worker reads it from the container).</summary>
    public WorkerTests(ApiFactory factory, PostgresFixture postgres)
    {
        _postgres = postgres;
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask InitializeAsync()
    {
        await _postgres.ResetAsync();
        _app.Services.GetRequiredService<MemoryMailer>().Clear();
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(new EmployerEntity
        {
            Id = EmployerId,
            Name = "Northpoint Kitchen",
            Contact = "Bo Boss",
            Email = "boss@example.test",
            Location = Location.Toronto,
            Joined = Fixtures.Now.AddDays(-60),
        });
        foreach (var n in new[] { 1, 2 })
        {
            db.Members.Add(new MemberEntity
            {
                // Finished joining: signed, with a confirmed number of their own.
                AgreementVersion = SampleAgreement.Version,
                AgreementName = "Test Member",
                AgreementSignedAt = Fixtures.Now,
                PhoneE164 = TestJoining.NextE164(),
                PhoneVerifiedAt = Fixtures.Now,
                Id = Fixtures.Id(n),
                Name = $"Member{n} Test",
                Email = $"m{n}@example.test",
                Location = Location.Toronto,
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = MembershipId.Standard,
                Status = MemberStatus.Available,
                Joined = Fixtures.Now.AddDays(-50 + n),
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
        }
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();

    /// <summary>Posts an opening for two members to line up behind; member 1 is offered it.</summary>
    private async Task<Guid> PostOpeningAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<RotationEngine>();
        var (opening, _) = await engine.PostOpeningAsync(new NewOpening(
            EmployerId, "Line cook cover", Category.Culinary, WorkKind.Cover, CoverReason.SickDay, Location.Toronto,
            Workplace.OnSite, OpeningHours.Full, Fixtures.Today.AddDays(7), Fixtures.Today.AddDays(8), new Pay(2000, PayPeriod.Hour),
            "Cover a sick day.", [], [], 1), Origin.Posted, Ct);
        return opening.Id;
    }

    private async Task<QueueState> StateOf(Guid openingId, int member)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.QueueEntries.AsNoTracking().Where(e => e.OpeningId == openingId && e.MemberId == Fixtures.Id(member))
            .Select(e => e.State).SingleAsync(Ct);
    }

    [Fact]
    public async Task Tick_expires_and_reoffers()
    {
        var opening = await PostOpeningAsync();
        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));

        var report = await Worker.RunOnceAsync(_app.Services, Ct);

        Assert.NotNull(report);
        Assert.Equal(1, report.Expired);
        Assert.Equal(Fixtures.Id(2), Assert.Single(report.Offers).MemberId);
        Assert.Equal(QueueState.Expired, await StateOf(opening, 1));
        Assert.Equal(QueueState.Offered, await StateOf(opening, 2));
        // The offer is mailed in the same pass.
        var mail = Assert.Single(Mailer.Sent);
        Assert.Equal(["m2@example.test"], mail.To);
    }

    [Fact]
    public async Task Overlapping_ticks_do_not_double_work()
    {
        var opening = await PostOpeningAsync();
        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));

        // Another worker is mid-pass: it holds the single-instance lock on its own connection.
        await using (var other = await _app.Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync(Ct))
        {
            await using (var hold = new NpgsqlCommand("SELECT pg_advisory_lock(4242)", other))
                await hold.ExecuteNonQueryAsync(Ct);

            Assert.Null(await Worker.RunOnceAsync(_app.Services, Ct));
            Assert.Equal(QueueState.Offered, await StateOf(opening, 1));
            Assert.Empty(Mailer.Sent);

            await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(4242)", other);
            await release.ExecuteNonQueryAsync(Ct);
        }

        // Once it lets go, the next pass does the work, and the lock is free again afterwards.
        Assert.Equal(1, (await Worker.RunOnceAsync(_app.Services, Ct))?.Expired);
        Assert.Equal(0, (await Worker.RunOnceAsync(_app.Services, Ct))?.Expired);
    }

    [Fact]
    public async Task A_mail_that_fails_does_not_fail_the_pass()
    {
        var opening = await PostOpeningAsync();
        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));
        using var failing = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, ThrowingMailer>()));

        var report = await Worker.RunOnceAsync(failing.Services, Ct);

        Assert.Equal(1, report?.Expired);
        Assert.Equal(QueueState.Offered, await StateOf(opening, 2));
    }

    /// <summary>An app whose database tick fails: the engine cannot be built.</summary>
    private WebApplicationFactory<Program> BrokenEngineApp() =>
        _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddScoped<RotationEngine>(_ => throw new InvalidOperationException("tick failed"))));

    [Fact]
    public async Task The_lock_is_released_when_the_pass_throws()
    {
        using var broken = BrokenEngineApp();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Worker.RunOnceAsync(broken.Services, Ct));

        // Not skipped: the failed pass let go of 4242.
        Assert.NotNull(await Worker.RunOnceAsync(_app.Services, Ct));
    }

    [Fact]
    public async Task RunAsync_exits_1_when_the_pass_fails_and_0_when_cancelled()
    {
        using var broken = BrokenEngineApp();
        Assert.Equal(1, await Worker.RunAsync(broken.Services, Ct));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.Equal(0, await Worker.RunAsync(_app.Services, cancelled.Token));
        Assert.Equal(0, await Worker.RunAsync(_app.Services, Ct));
    }

    private sealed class ThrowingMailer : IMailer
    {
        public Task SendAsync(MailMessage m, CancellationToken ct) => throw new InvalidOperationException("mail is down");
    }
}
