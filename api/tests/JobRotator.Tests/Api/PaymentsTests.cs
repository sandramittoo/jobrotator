using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Services;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public class PaymentsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Acme = Fixtures.Id(200);
    private static readonly Guid Rival = Fixtures.Id(201);
    private static readonly Guid AcmeOpening = Fixtures.Id(110);
    private static readonly Guid RivalOpening = Fixtures.Id(111);
    private static readonly Guid Ada = Fixtures.Id(1);
    private static readonly Guid Vera = Fixtures.Id(2);
    private static readonly Guid Line = Fixtures.Id(120);

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        factory.Stripe.Clear();
        await SeedAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient As(string clerkId) => factory.CreateClient().SignedInAs(clerkId);

    private static async Task<JsonElement> Body(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement;

    private AppDbContext NewDb() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    /// <summary>Two employers with an opening each, Ada (standard plan) waiting in a line, and Vera on the free volunteer plan.</summary>
    private async Task SeedAsync()
    {
        await using var db = NewDb();
        foreach (var (id, name) in new[] { (Acme, "Acme Kitchen"), (Rival, "Rival Kitchen") })
            db.Employers.Add(new EmployerEntity { Id = id, Name = name, Contact = "Boss", Email = $"{name[..4]}@example.test", Location = Location.Toronto, Joined = Fixtures.Now });
        foreach (var (id, employer) in new[] { (AcmeOpening, Acme), (RivalOpening, Rival), (Line, Acme) })
            db.Openings.Add(new OpeningEntity
            {
                Id = id,
                EmployerId = employer,
                Title = "Line cook cover",
                Field = Category.Culinary,
                Kind = WorkKind.Cover,
                Location = Location.Toronto,
                Workplace = Workplace.OnSite,
                Hours = OpeningHours.Full,
                Start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
                Spots = 1,
                Status = OpeningStatus.Open,
                Posted = Fixtures.Now,
                Origin = Origin.Posted,
                PayAmount = 2000,
                PayPeriod = PayPeriod.Hour,
            });
        foreach (var (id, name, plan) in new[] { (Ada, "Ada Member", MembershipId.Standard), (Vera, "Vera Member", MembershipId.Volunteer) })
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
                Email = $"{name[..3].ToLowerInvariant()}@example.test",
                Location = Location.Toronto,
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = plan,
                Status = MemberStatus.Available,
                Joined = Fixtures.Now,
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
        db.QueueEntries.Add(new QueueEntryEntity { OpeningId = Line, MemberId = Ada, Tier = 0, SameCity = true, State = QueueState.Waiting, Position = 3 });
        foreach (var (clerk, role, member, employer) in new (string, Role, Guid?, Guid?)[]
                 { ("user_acme", Role.Employer, null, Acme), ("user_rival", Role.Employer, null, Rival), ("user_ada", Role.Member, Ada, null), ("user_vera", Role.Member, Vera, null), ("user_root", Role.Admin, null, null) })
            db.Accounts.Add(new AccountEntity { ClerkUserId = clerk, Role = role, MemberId = member, EmployerId = employer, CreatedAt = Fixtures.Now });
        await db.SaveChangesAsync(Ct);
    }

    // ---- webhook helpers: Stripe signs "{t}.{payload}" with HMAC-SHA256 and sends t=..,v1=.. ----

    private static string Signature(string payload, string secret, long? at = null)
    {
        var t = (at ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToString(CultureInfo.InvariantCulture);
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{t}.{payload}"));
        return $"t={t},v1={Convert.ToHexStringLower(mac)}";
    }

    private async Task<HttpResponseMessage> Hook(string payload, string? signature = null, HttpClient? client = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/v1/webhooks/stripe") { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        if (signature != "none") req.Headers.Add("Stripe-Signature", signature ?? Signature(payload, ApiFactory.StripeWebhookSecret));
        return await (client ?? factory.CreateClient()).SendAsync(req, Ct);
    }

    private static string Event(string id, string type, object obj, long? created = null) => JsonSerializer.Serialize(new
    {
        id,
        @object = "event",
        type,
        created = created ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        livemode = false,
        data = new { @object = obj },
    });

    private static string Session(string eventId, string sessionId, string plan, long amount, string? openingId = null, Guid? employerId = null, string payment = "paid") =>
        Event(eventId, "checkout.session.completed", new
        {
            id = sessionId,
            @object = "checkout.session",
            mode = "payment",
            payment_status = payment,
            amount_total = amount,
            currency = "cad",
            metadata = new Dictionary<string, string?>
            {
                ["kind"] = "advert",
                ["planId"] = plan,
                ["openingId"] = openingId,
                ["employerId"] = employerId?.ToString(),
            }.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value),
        });

    private static string Subscription(string eventId, string type, string status, Guid member, string subId = "sub_1", string? plan = "standard", long? created = null) =>
        Event(eventId, type, new
        {
            id = subId,
            @object = "subscription",
            status,
            customer = "cus_1",
            metadata = new Dictionary<string, string?> { ["kind"] = "membership", ["memberId"] = member.ToString(), ["plan"] = plan }.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value),
            items = new { @object = "list", data = new[] { new { id = "si_1", @object = "subscription_item", current_period_end = 1_798_000_000L } } },
        }, created);

    private async Task<List<PaymentEntity>> Payments()
    {
        await using var db = NewDb();
        return await db.Payments.AsNoTracking().ToListAsync(Ct);
    }

    // ---- payments not set up ----

    /// <summary>The same app with the disabled gateway and no Stripe webhook secret, as a deployment with no Stripe keys runs.</summary>
    private WebApplicationFactory<Program> PaymentsOff() => factory.WithWebHostBuilder(b =>
    {
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["STRIPE_WEBHOOK_SECRET"] = "" }));
        b.ConfigureServices(s => s.AddSingleton<IStripeGateway, DisabledStripeGateway>());
    });

    private static async Task AssertNotSetUp(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
        var body = await Body(res);
        Assert.Equal("Payments are not set up yet.", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Checkout_endpoints_answer_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();

        await AssertNotSetUp(await off.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct));
        await AssertNotSetUp(await off.CreateClient().SignedInAs("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct));
        await AssertNotSetUp(await off.CreateClient().SignedInAs("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct));
    }

    [Fact]
    public async Task The_stripe_webhook_answers_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();
        var payload = Session("evt_off", "cs_off", "standard", 9900);

        await AssertNotSetUp(await Hook(payload, client: off.CreateClient()));
    }

    // ---- webhook ----

    [Fact]
    public async Task Webhook_with_bad_signature_is_400()
    {
        var payload = Session("evt_bad", "cs_bad", "featured", 24900, AcmeOpening.ToString(), Acme);
        var staleAt = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();

        foreach (var signature in new[] { "none", "t=1,v1=deadbeef", Signature(payload, "whsec_wrong"), Signature(payload, ApiFactory.StripeWebhookSecret, staleAt), Signature(payload + " ", ApiFactory.StripeWebhookSecret) })
        {
            var res = await Hook(payload, signature);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            var body = await Body(res);
            Assert.False(body.GetProperty("ok").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        }

        Assert.Empty(await Payments());
        await using var db = NewDb();
        Assert.Empty(await db.StripeEvents.ToListAsync(Ct));
        Assert.Null((await db.Openings.AsNoTracking().SingleAsync(o => o.Id == AcmeOpening, Ct)).FeaturedUntil);
    }

    [Fact]
    public async Task Webhook_is_idempotent()
    {
        var payload = Session("evt_once", "cs_once", "standard", 9900, employerId: Acme);

        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);

        var rows = await Payments();
        var row = Assert.Single(rows);
        Assert.Equal(("advert", "cs_once", 9900L, "CAD", "standard", Acme), (row.Kind, row.StripeSessionId, row.AmountCents, row.Currency, row.PlanId, row.EmployerId));
        Assert.Equal("paid", row.Status);
        await using var db = NewDb();
        Assert.Equal("evt_once", Assert.Single(await db.StripeEvents.ToListAsync(Ct)).Id);
    }

    [Fact]
    public async Task Webhook_is_idempotent_when_the_same_event_arrives_at_once()
    {
        var payload = Session("evt_race", "cs_race", "featured", 24900, AcmeOpening.ToString(), Acme);
        var client = factory.CreateClient();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Hook(payload, client: client)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await Payments());
        await using var db = NewDb();
        Assert.Single(await db.StripeEvents.ToListAsync(Ct));
    }

    [Fact]
    public async Task Featured_payment_features_the_opening()
    {
        var before = DateTimeOffset.UtcNow;
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_f", "cs_f", "featured", 24900, AcmeOpening.ToString(), Acme))).StatusCode);

        await using var db = NewDb();
        var until = (await db.Openings.AsNoTracking().SingleAsync(o => o.Id == AcmeOpening, Ct)).FeaturedUntil;
        Assert.NotNull(until);
        Assert.InRange(until.Value, before.AddDays(30), DateTimeOffset.UtcNow.AddDays(30));
        Assert.Null((await db.Openings.AsNoTracking().SingleAsync(o => o.Id == RivalOpening, Ct)).FeaturedUntil);
        Assert.Equal(24900, (await Payments()).Single().AmountCents);
    }

    [Fact]
    public async Task Featured_payment_does_not_feature_an_opening_the_payer_does_not_own_or_that_is_unpaid_or_standard()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x1", "cs_x1", "featured", 24900, RivalOpening.ToString(), Acme))).StatusCode);   // not Acme's
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x2", "cs_x2", "featured", 24900, Guid.NewGuid().ToString(), Acme))).StatusCode); // no such opening
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x3", "cs_x3", "featured", 24900, AcmeOpening.ToString(), Acme, payment: "unpaid"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(Session("evt_x4", "cs_x4", "standard", 9900, AcmeOpening.ToString(), Acme))).StatusCode);

        await using var db = NewDb();
        Assert.All(await db.Openings.AsNoTracking().ToListAsync(Ct), o => Assert.Null(o.FeaturedUntil));
        Assert.Equal(4, (await Payments()).Count);
    }

    [Fact]
    public async Task Membership_session_is_recorded_as_a_membership_payment()
    {
        var payload = Event("evt_m", "checkout.session.completed", new
        {
            id = "cs_m",
            @object = "checkout.session",
            mode = "subscription",
            payment_status = "paid",
            amount_total = 1000,
            currency = "cad",
            metadata = new { kind = "membership", memberId = Ada.ToString(), plan = "standard" },
        });

        Assert.Equal(HttpStatusCode.OK, (await Hook(payload)).StatusCode);

        var row = Assert.Single(await Payments());
        Assert.Equal(("membership", Ada, "standard", 1000L), (row.Kind, row.MemberId, row.PlanId, row.AmountCents));
    }

    [Fact]
    public async Task Subscription_events_keep_one_row_per_member()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_s1", "customer.subscription.created", "active", Ada))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_s2", "customer.subscription.updated", "past_due", Ada))).StatusCode);

        await using var db = NewDb();
        var row = await db.Subscriptions.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((Ada, MembershipId.Standard, "cus_1", "sub_1", "past_due"), (row.MemberId, row.Plan, row.StripeCustomerId, row.StripeSubscriptionId, row.Status));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_798_000_000), row.CurrentPeriodEnd);
    }

    [Fact]
    public async Task Lapsed_subscription_keeps_place()
    {
        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_l1", "customer.subscription.created", "active", Ada))).StatusCode);
        var (memberBefore, lineBefore) = await Snapshot();

        Assert.Equal(HttpStatusCode.OK, (await Hook(Subscription("evt_l2", "customer.subscription.deleted", "canceled", Ada))).StatusCode);

        var (memberAfter, lineAfter) = await Snapshot();
        Assert.Equal(MemberStatus.Available, memberAfter.Status);
        Assert.Equal(memberBefore, memberAfter);
        Assert.Equal(lineBefore, lineAfter);
        Assert.Equal((QueueState.Waiting, 3), (lineAfter.Single().State, lineAfter.Single().Position));
        await using var db = NewDb();
        Assert.Equal("canceled", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task A_late_subscription_update_does_not_revive_a_cancelled_subscription()
    {
        await Hook(Subscription("evt_o1", "customer.subscription.deleted", "canceled", Ada));
        await Hook(Subscription("evt_o2", "customer.subscription.updated", "active", Ada));

        await using var db = NewDb();
        Assert.Equal("canceled", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    private static readonly long T0 = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();

    [Fact]
    public async Task An_older_update_arriving_late_leaves_the_newer_status()
    {
        await Hook(Subscription("evt_n1", "customer.subscription.created", "active", Ada, created: T0));
        await Hook(Subscription("evt_n2", "customer.subscription.updated", "past_due", Ada, created: T0 + 20));
        await Hook(Subscription("evt_n3", "customer.subscription.updated", "active", Ada, created: T0 + 10));

        await using var db = NewDb();
        Assert.Equal("past_due", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task An_old_subscriptions_late_update_does_not_replace_a_newer_subscription()
    {
        await Hook(Subscription("evt_b1", "customer.subscription.created", "active", Ada, subId: "sub_A", created: T0));
        await Hook(Subscription("evt_b2", "customer.subscription.created", "active", Ada, subId: "sub_B", created: T0 + 20));
        await Hook(Subscription("evt_b3", "customer.subscription.updated", "past_due", Ada, subId: "sub_A", created: T0 + 10));

        await using var db = NewDb();
        var row = await db.Subscriptions.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(("sub_B", "active"), (row.StripeSubscriptionId, row.Status));
    }

    [Fact]
    public async Task Created_and_updated_arriving_together_for_a_new_member_both_succeed_and_the_newer_wins()
    {
        var client = factory.CreateClient();
        var results = await Task.WhenAll(
            Hook(Subscription("evt_r1", "customer.subscription.created", "incomplete", Ada, created: T0), client: client),
            Hook(Subscription("evt_r2", "customer.subscription.updated", "active", Ada, created: T0 + 5), client: client));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await using var db = NewDb();
        Assert.Equal("active", (await db.Subscriptions.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public async Task A_new_subscription_without_a_plan_in_its_metadata_takes_the_members_plan_even_when_that_is_student()
    {
        await using (var db = NewDb())
        {
            (await db.Members.SingleAsync(m => m.Id == Ada, Ct)).Plan = MembershipId.Student;
            await db.SaveChangesAsync(Ct);
        }
        await Hook(Subscription("evt_p1", "customer.subscription.created", "active", Ada, plan: null));

        await using var check = NewDb();
        Assert.Equal(MembershipId.Student, (await check.Subscriptions.AsNoTracking().SingleAsync(Ct)).Plan);

        // An update with no plan keeps what the row has, even if the member has since changed plan.
        await Hook(Subscription("evt_p2", "customer.subscription.updated", "past_due", Ada, plan: null));
        await using var after = NewDb();
        Assert.Equal(MembershipId.Student, (await after.Subscriptions.AsNoTracking().SingleAsync(Ct)).Plan);
    }

    [Fact]
    public async Task A_correctly_signed_body_that_is_not_an_event_is_400()
    {
        foreach (var payload in new[] { "not json at all", "{\"id\":", "[]", "" })
        {
            var res = await Hook(payload);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
        }
    }

    [Fact]
    public async Task Events_we_do_not_use_are_acknowledged_and_remembered()
    {
        var res = await Hook(Event("evt_other", "charge.refunded", new { id = "ch_1", @object = "charge" }));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        await using var db = NewDb();
        Assert.Single(await db.StripeEvents.ToListAsync(Ct));
        Assert.Empty(await Payments());
    }

    /// <summary>Ada's status and plan, and every line entry (opening, member, state, tier, position), as plain values that compare by content.</summary>
    private async Task<((MemberStatus Status, MembershipId Plan, DateOnly AvailableFrom), List<(Guid Opening, Guid Member, QueueState State, int Tier, int Position)> Lines)> Snapshot()
    {
        await using var db = NewDb();
        var m = await db.Members.AsNoTracking().SingleAsync(x => x.Id == Ada, Ct);
        var lines = (await db.QueueEntries.AsNoTracking().OrderBy(q => q.OpeningId).ThenBy(q => q.MemberId).ToListAsync(Ct))
            .Select(q => (q.OpeningId, q.MemberId, q.State, q.Tier, q.Position)).ToList();
        return ((m.Status, m.Plan, m.AvailableFrom), lines);
    }

    // ---- checkout ----

    [Fact]
    public async Task Advert_checkout_opens_a_session_at_the_plan_price()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured" }, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.StartsWith("https://checkout.stripe.test/", body.GetProperty("url").GetString());
        var req = Assert.Single(factory.Stripe.Requests);
        Assert.Equal((24900L, false, "txcd_10000000", "Job Rotator: Featured listing"), (req.AmountCents, req.Monthly, req.TaxCode, req.Name));
        Assert.Equal("Top placement and a spot on the home page.", req.Description);
        Assert.Equal($"{ApiFactory.AllowedOrigin}/?checkout=success&session_id={{CHECKOUT_SESSION_ID}}", req.SuccessUrl);
        Assert.Equal($"{ApiFactory.AllowedOrigin}/?checkout=cancelled", req.CancelUrl);
        Assert.Equal(new Dictionary<string, string> { ["kind"] = "advert", ["planId"] = "featured" }, req.Metadata);
        Assert.Equal(["card"], req.PaymentMethodTypes);

        await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct);
        Assert.Equal(9900, factory.Stripe.Requests[1].AmountCents);
    }

    [Fact]
    public async Task Advert_checkout_rejects_an_unknown_plan()
    {
        foreach (var plan in new object?[] { "gold", null, "" })
        {
            var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = plan }, Ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            Assert.Equal("Choose a package.", (await Body(res)).GetProperty("errors").GetProperty("planId").GetString());
        }
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task Advert_checkout_for_an_opening_needs_its_employer()
    {
        var anon = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var member = await As("user_ada").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var rival = await As("user_rival").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        var missing = await As("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = Guid.NewGuid() }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, member.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rival.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Empty(factory.Stripe.Requests);

        var ok = await As("user_acme").PostAsJsonAsync("/v1/checkout/advert", new { planId = "featured", openingId = AcmeOpening }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var meta = factory.Stripe.Requests.Single().Metadata;
        Assert.Equal((AcmeOpening.ToString(), Acme.ToString()), (meta["openingId"], meta["employerId"]));
    }

    [Fact]
    public async Task Advert_checkout_says_so_when_stripe_is_down()
    {
        factory.Stripe.Down = true;

        var res = await factory.CreateClient().PostAsJsonAsync("/v1/checkout/advert", new { planId = "standard" }, Ct);

        Assert.Equal(HttpStatusCode.BadGateway, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Member_checkout_opens_a_monthly_subscription_at_the_plan_price()
    {
        var res = await As("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith("https://checkout.stripe.test/", (await Body(res)).GetProperty("url").GetString());
        var req = Assert.Single(factory.Stripe.Requests);
        Assert.Equal((1000L, true), (req.AmountCents, req.Monthly));
        Assert.Equal(new Dictionary<string, string> { ["kind"] = "membership", ["memberId"] = Ada.ToString(), ["plan"] = "standard" }, req.Metadata);
        Assert.Equal("ada@example.test", req.CustomerEmail);
        Assert.Equal(["card"], req.PaymentMethodTypes);
    }

    [Theory]
    [InlineData(MembershipId.Student, 500)]
    [InlineData(MembershipId.Senior, 500)]
    public async Task Member_checkout_prices_follow_the_plan(MembershipId plan, long cents)
    {
        await using (var db = NewDb())
        {
            (await db.Members.SingleAsync(m => m.Id == Ada, Ct)).Plan = plan;
            await db.SaveChangesAsync(Ct);
        }

        await As("user_ada").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(cents, factory.Stripe.Requests.Single().AmountCents);
    }

    [Fact]
    public async Task Volunteer_checkout_is_422()
    {
        var res = await As("user_vera").PostAsync("/v1/me/subscription/checkout", null, Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal("The volunteer plan is free.", (await Body(res)).GetProperty("message").GetString());
        Assert.Empty(factory.Stripe.Requests);
    }

    [Fact]
    public async Task Member_checkout_is_for_members()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/v1/me/subscription/checkout", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").PostAsync("/v1/me/subscription/checkout", null, Ct)).StatusCode);
    }

    // ---- admin ----

    [Fact]
    public async Task Admin_lists_payments_newest_first_and_others_cannot()
    {
        await Hook(Session("evt_a1", "cs_a1", "standard", 9900, employerId: Acme));
        await Task.Delay(20, Ct);
        await Hook(Session("evt_a2", "cs_a2", "featured", 24900, AcmeOpening.ToString(), Acme));

        var res = await As("user_root").GetAsync("/v1/admin/payments", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var rows = (await Body(res)).GetProperty("payments").EnumerateArray().ToList();
        Assert.Equal(new[] { "cs_a2", "cs_a1" }, rows.Select(r => r.GetProperty("stripeSessionId").GetString()));
        Assert.Equal(24900, rows[0].GetProperty("amountCents").GetInt64());
        Assert.Equal("advert", rows[0].GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await As("user_acme").GetAsync("/v1/admin/payments", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/v1/admin/payments", Ct)).StatusCode);
    }

    // ---- checkout status ----

    [Fact]
    public async Task Checkout_status_reports_a_paid_session_in_cents()
    {
        factory.Stripe.Sessions["cs_paid"] = new CheckoutStatus(Paid: true, AmountCents: 24900, Currency: "CAD");

        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_paid", Ct);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await Body(res);
        Assert.True(body.GetProperty("paid").GetBoolean());
        Assert.Equal(24900, body.GetProperty("amountCents").GetInt64());
        Assert.Equal("CAD", body.GetProperty("currency").GetString());
    }

    [Fact]
    public async Task Checkout_status_of_an_unknown_session_is_404()
    {
        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/cs_nobody", Ct);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("We could not find that payment.", (await Body(res)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Checkout_status_needs_a_session_id()
    {
        var res = await factory.CreateClient().GetAsync("/v1/checkout/sessions/pi_not_a_session", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await Body(res)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Checkout_status_answers_503_when_payments_are_not_set_up()
    {
        using var off = PaymentsOff();

        var res = await off.CreateClient().GetAsync("/v1/checkout/sessions/cs_paid", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
    }
}
