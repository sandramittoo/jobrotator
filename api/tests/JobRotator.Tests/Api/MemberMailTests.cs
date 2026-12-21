using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using JobRotator.Api.Commands;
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
public sealed class MemberMailTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid EmployerId = Fixtures.Id(200);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _clock = new(Fixtures.Now);
    private readonly WebApplicationFactory<Program> _app;

    public MemberMailTests(ApiFactory factory, PostgresFixture postgres)
    {
        _postgres = postgres;
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask InitializeAsync()
    {
        await _postgres.ResetAsync();
        Mailer.Clear();
        _clock.SetUtcNow(Fixtures.Now);
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Employers.Add(new EmployerEntity
        {
            Id = EmployerId,
            Name = "Northpoint <Kitchen> & Co",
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
            db.Accounts.Add(new AccountEntity { ClerkUserId = $"user_m{n}", Role = Role.Member, MemberId = Fixtures.Id(n), CreatedAt = Fixtures.Now });
        }
        await db.SaveChangesAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private MemoryMailer Mailer => _app.Services.GetRequiredService<MemoryMailer>();

    /// <summary>Posts an opening starting <paramref name="daysOut"/> days from the fixed today; member 1 is offered it. Returns it and the offers made.</summary>
    private async Task<(Guid Id, IReadOnlyList<OfferEvent> Offers)> PostOpeningAsync(int daysOut = 7, string title = "Line cook <b>cover</b>")
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var (opening, offers) = await scope.ServiceProvider.GetRequiredService<RotationEngine>().PostOpeningAsync(new NewOpening(
            EmployerId, title, Category.Culinary, WorkKind.Cover, CoverReason.SickDay, Location.Toronto,
            Workplace.OnSite, OpeningHours.Full, Fixtures.Today.AddDays(daysOut), Fixtures.Today.AddDays(daysOut + 1), new Pay(2050, PayPeriod.Hour),
            "Cover a sick day.", [], [], 1), Origin.Posted, Ct);
        return (opening.Id, offers);
    }

    private async Task NotifyAsync(IReadOnlyList<OfferEvent> offers)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OfferNotifier>().SendAsync(offers, Ct);
    }

    [Fact]
    public async Task Offer_sends_one_email()
    {
        var (_, offers) = await PostOpeningAsync();

        await NotifyAsync(offers);

        var mail = Assert.Single(Mailer.Sent);
        Assert.Equal(["m1@example.test"], mail.To);
        Assert.Equal("You have an offer: Line cook <b>cover</b>", mail.Subject);
        // 7 days out is a 48 hour window from 15:00 UTC, which is 10:00 in Toronto.
        Assert.Contains("Answer by Sat 19 Dec, 10:00 am", mail.Text);
        Assert.Contains("Northpoint <Kitchen> & Co", mail.Text);
        Assert.Contains("Thu 24 Dec", mail.Text);
        Assert.Contains("$20.50 per hour", mail.Text);
        Assert.Contains("https://jobrotator.test/account", mail.Text);
        Assert.Contains("https://jobrotator.test/account", mail.Html);
        // Everything an employer typed is encoded in the HTML.
        Assert.Contains("Line cook &lt;b&gt;cover&lt;/b&gt;", mail.Html);
        Assert.Contains("Northpoint &lt;Kitchen&gt; &amp; Co", mail.Html);
        Assert.DoesNotContain("<b>", mail.Html);
        Assert.DoesNotContain('\u2014', mail.Html + mail.Text + mail.Subject);
    }

    private async Task<int> RemindedCountAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().QueueEntries.AsNoTracking().CountAsync(q => q.RemindedAt != null, Ct);
    }

    [Fact]
    public async Task Reminder_sent_once()
    {
        await PostOpeningAsync();
        Mailer.Clear();

        // 40 hours in, 8 hours are left: too early.
        _clock.Advance(TimeSpan.FromHours(40));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Empty(Mailer.Sent);

        // Two passes inside the last two hours: one reminder.
        _clock.Advance(TimeSpan.FromHours(7) + TimeSpan.FromMinutes(30));
        await Worker.RunOnceAsync(_app.Services, Ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await Worker.RunOnceAsync(_app.Services, Ct);

        var mail = Assert.Single(Mailer.Sent);
        Assert.Equal(["m1@example.test"], mail.To);
        Assert.Equal("Your offer ends soon: Line cook <b>cover</b>", mail.Subject);
        Assert.Contains("Answer by Sat 19 Dec, 10:00 am", mail.Text);
        Assert.Contains("Line cook &lt;b&gt;cover&lt;/b&gt;", mail.Html);
        Assert.Equal(1, await RemindedCountAsync());
    }

    [Fact]
    public async Task Reminder_for_a_short_window_waits_for_half_of_it()
    {
        // 11 hours before 08:00 Toronto on the 18th: the window is 2 hours, so the reminder is due with 1 hour left.
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 18, 2, 0, 0, TimeSpan.Zero));
        await PostOpeningAsync(daysOut: 1);
        Mailer.Clear();

        _clock.Advance(TimeSpan.FromMinutes(50));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Empty(Mailer.Sent);

        _clock.Advance(TimeSpan.FromMinutes(15));
        await Worker.RunOnceAsync(_app.Services, Ct);
        Assert.Single(Mailer.Sent);
    }

    [Fact]
    public async Task Overlapping_reminder_passes_send_once()
    {
        await PostOpeningAsync();
        Mailer.Clear();
        _clock.Advance(TimeSpan.FromHours(47));

        // Two notifiers racing (no worker lock between them): the database decides who reminds.
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = _app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<OfferNotifier>().RemindAsync(Ct);
        }));

        Assert.Single(Mailer.Sent);
    }

    [Fact]
    public async Task A_reminder_is_not_sent_for_an_offer_that_ran_out_while_earlier_mails_were_going()
    {
        await PostOpeningAsync(title: "First cover");
        await PostOpeningAsync(title: "Second cover");
        _clock.Advance(TimeSpan.FromHours(47));
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            // Both offers are due a reminder when the pass starts.
            var due = await scope.ServiceProvider.GetRequiredService<AppDbContext>().QueueEntries.CountAsync(q => q.State == QueueState.Offered && q.RemindedAt == null, Ct);
            Assert.Equal(2, due);
        }
        // Sending the first mail takes so long that both offers have run out before the second would be claimed.
        using var slow = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer>(new SlowMailer(_clock))));
        var slowMailer = (SlowMailer)slow.Services.GetRequiredService<IMailer>();

        await using (var scope = slow.Services.CreateAsyncScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<OfferNotifier>().RemindAsync(Ct));

        Assert.Equal(1, slowMailer.Count);
        Assert.Equal(1, await RemindedCountAsync());
    }

    [Fact]
    public async Task A_reminder_does_not_go_out_for_an_answered_offer()
    {
        var (opening, _) = await PostOpeningAsync();
        _clock.Advance(TimeSpan.FromHours(47));
        var res = await _app.CreateClient().SignedInAs("user_m1").PostAsJsonAsync($"/v1/me/offers/{opening}", new { accept = false }, Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Mailer.Clear();

        await Worker.RunOnceAsync(_app.Services, Ct);

        // Member 2 was offered it just now, with a fresh window; member 1 answered and is not reminded.
        Assert.Empty(Mailer.Sent);
    }

    [Fact]
    public async Task Mail_failure_does_not_undo_a_response()
    {
        var (opening, _) = await PostOpeningAsync();
        using var failing = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, ThrowingMailer>()));

        // Passing makes an offer to member 2, whose email fails.
        var res = await failing.CreateClient().SignedInAs("user_m1").PostAsJsonAsync($"/v1/me/offers/{opening}", new { accept = false }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var line = await db.QueueEntries.AsNoTracking().Where(q => q.OpeningId == opening).ToDictionaryAsync(q => q.MemberId, q => q.State, Ct);
        Assert.Equal(QueueState.Declined, line[Fixtures.Id(1)]);
        Assert.Equal(QueueState.Offered, line[Fixtures.Id(2)]);
    }

    [Fact]
    public async Task Accepting_works_when_mail_is_down()
    {
        var (opening, _) = await PostOpeningAsync();
        using var failing = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, ThrowingMailer>()));

        var res = await failing.CreateClient().SignedInAs("user_m1").PostAsJsonAsync($"/v1/me/offers/{opening}", new { accept = true }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var scope = _app.Services.CreateAsyncScope();
        Assert.Equal(MemberStatus.Placed, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Members.Where(m => m.Id == Fixtures.Id(1)).Select(m => m.Status).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_failed_reminder_does_not_fail_the_pass()
    {
        await PostOpeningAsync();
        _clock.Advance(TimeSpan.FromHours(47));
        using var failing = _app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMailer, ThrowingMailer>()));

        Assert.NotNull(await Worker.RunOnceAsync(failing.Services, Ct));
    }

    [Fact]
    public void Times_and_money_do_not_depend_on_the_server_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var mail = MailTemplates.Offer("m@example.test", "Ada Test", "Cook", "Acme", new DateOnly(2026, 12, 24), new Pay(250000, PayPeriod.Month),
                new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero), "https://site.test");

            Assert.Contains("Answer by Fri 18 Dec, 3:00 pm", mail.Text);
            Assert.Contains("Thu 24 Dec", mail.Text);
            Assert.Contains("$2,500 per month", mail.Text);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    /// <summary>Counts what it sends, and the first send takes three hours of the test clock.</summary>
    private sealed class SlowMailer(FakeTimeProvider clock) : IMailer
    {
        public int Count { get; private set; }

        public Task SendAsync(MailMessage m, CancellationToken ct)
        {
            if (Count++ == 0) clock.Advance(TimeSpan.FromHours(3));
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingMailer : IMailer
    {
        public Task SendAsync(MailMessage m, CancellationToken ct) => throw new InvalidOperationException("mail is down");
    }
}
